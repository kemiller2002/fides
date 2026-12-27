namespace Fides.Hosting.Aws

open System
open System.Collections.Generic
open System.Threading.Tasks
open Amazon.DynamoDBv2
open Amazon.DynamoDBv2.Model
open Fides

/// The authority's store on DynamoDB (DF-FIDES-2026-0020): one table, one
/// item per record, keyed by `pk`, with the instant it stops existing in
/// `expires` (epoch seconds), which is also the table's time-to-live
/// attribute. DynamoDB deletes expired items late, so every read checks the
/// instant itself. A failure of any kind is `StoreFailed`: the authority
/// then fails closed.
module DynamoStore =
    /// The calls the store makes, so that tests can stand in for DynamoDB.
    type Calls =
        { Get: GetItemRequest -> Task<GetItemResponse>
          Put: PutItemRequest -> Task<PutItemResponse>
          Delete: DeleteItemRequest -> Task<DeleteItemResponse> }

    let private key (value: string) =
        Dictionary<string, AttributeValue>(dict [ "pk", AttributeValue(S = value) ])

    let private item (pk: string) (value: string) (expires: DateTimeOffset) =
        Dictionary<string, AttributeValue>(
            dict
                [ "pk", AttributeValue(S = pk)
                  "v", AttributeValue(S = value)
                  // Clamped: a record never outlives ten years, whatever it asks.
                  "expires", AttributeValue(N = string ((min expires (DateTimeOffset.UtcNow.AddYears 10)).ToUnixTimeSeconds())) ]
        )

    /// A stored value, if the item holds one that has not run out.
    let live (now: DateTimeOffset) (attributes: Dictionary<string, AttributeValue> | null) =
        match attributes with
        | null -> None
        | attributes ->
            match attributes.TryGetValue "v", attributes.TryGetValue "expires" with
            | (true, value), (true, expires) ->
                match Int64.TryParse expires.N with
                | true, seconds when now.ToUnixTimeSeconds() < seconds -> Option.ofObj value.S
                | _ -> None
            | _ -> None

    /// The store over a table.
    let store (calls: Calls) (now: unit -> DateTimeOffset) (table: string) (op: StoreOp) : Task<StoreResult> =
        task {
            try
                match op with
                | StoreGet pk ->
                    let! response = calls.Get(GetItemRequest(TableName = table, Key = key pk, ConsistentRead = true))
                    return live (now ()) response.Item |> Option.map Found |> Option.defaultValue Missing
                | StorePut(pk, value, expires) ->
                    let! _ = calls.Put(PutItemRequest(TableName = table, Item = item pk value expires))
                    return Stored
                | StoreCreate(pk, value, expires) ->
                    try
                        // Absent, or present but already run out.
                        let request =
                            PutItemRequest(
                                TableName = table,
                                Item = item pk value expires,
                                ConditionExpression = "attribute_not_exists(pk) OR expires <= :now",
                                ExpressionAttributeValues = Dictionary<string, AttributeValue>(dict [ ":now", AttributeValue(N = string ((now ()).ToUnixTimeSeconds())) ])
                            )

                        let! _ = calls.Put request
                        return Stored
                    with :? ConditionalCheckFailedException ->
                        return Conflict
                | StoreReplace(pk, expected, value, expires) ->
                    try
                        // Present, not yet run out, and as it was read.
                        let request =
                            PutItemRequest(
                                TableName = table,
                                Item = item pk value expires,
                                ConditionExpression = "v = :expected AND expires > :now",
                                ExpressionAttributeValues =
                                    Dictionary<string, AttributeValue>(
                                        dict
                                            [ ":expected", AttributeValue(S = expected)
                                              ":now", AttributeValue(N = string ((now ()).ToUnixTimeSeconds())) ]
                                    ),
                                // What stood in the way, to tell a record that is gone from one that changed.
                                ReturnValuesOnConditionCheckFailure = ReturnValuesOnConditionCheckFailure.ALL_OLD
                            )

                        let! _ = calls.Put request
                        return Stored
                    with :? ConditionalCheckFailedException as refused ->
                        return (if (live (now ()) refused.Item).IsSome then Conflict else Missing)
                | StoreTake pk ->
                    // One delete that returns what it removed: atomic.
                    let! response = calls.Delete(DeleteItemRequest(TableName = table, Key = key pk, ReturnValues = ReturnValue.ALL_OLD))
                    return live (now ()) response.Attributes |> Option.map Found |> Option.defaultValue Missing
                | StoreDelete pk ->
                    let! _ = calls.Delete(DeleteItemRequest(TableName = table, Key = key pk))
                    return Stored
            with _ ->
                return StoreFailed
        }

    /// The store on real DynamoDB.
    let live' (client: AmazonDynamoDBClient) (table: string) =
        store
            { Get = fun request -> client.GetItemAsync request
              Put = fun request -> client.PutItemAsync request
              Delete = fun request -> client.DeleteItemAsync request }
            (fun () -> DateTimeOffset.UtcNow)
            table
