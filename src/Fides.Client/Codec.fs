namespace Fides.Client

open Fides
open Fides.JsonWrite

/// The client's stored records. They hold tokens or a verifier, so they go
/// only to the store the retention mode names, never anywhere else.
module Codec =
    let private retentionCode =
        function
        | MemoryOnly -> "memory"
        | SessionScoped -> "session"
        | Persistent _ -> "persistent"

    let private retentionOf (code: string) (disclosure: string option) =
        match code, disclosure with
        | "memory", _ -> Some MemoryOnly
        | "session", _ -> Some SessionScoped
        | "persistent", Some text -> PersistenceConsent.givenAfter text |> Result.toOption |> Option.map Persistent
        | _ -> None

    let private disclosureOf =
        function
        | Persistent consent -> Some(String(PersistenceConsent.disclosure consent))
        | _ -> None

    let encodePending (pending: PendingSignIn) =
        render (
            objectOf
                [ "state", Some(String pending.State)
                  "verifier", Some(String(Secret.reveal pending.Verifier))
                  "createdAt", Some(String(Protocol.formatInstant pending.CreatedAt))
                  "retention", Some(String(retentionCode pending.Retention))
                  "disclosure", disclosureOf pending.Retention ]
        )

    let decodePending (text: string) =
        text
        |> JsonRead.object (fun root ->
            match
                JsonRead.string "state" root,
                JsonRead.string "verifier" root |> Option.bind (Pkce.parseVerifier >> Result.toOption),
                JsonRead.string "createdAt" root |> Option.bind Protocol.parseInstant,
                JsonRead.string "retention" root |> Option.bind (fun r -> retentionOf r (JsonRead.string "disclosure" root))
            with
            | Some state, Some verifier, Some createdAt, Some retention ->
                Some { State = state; Verifier = verifier; CreatedAt = createdAt; Retention = retention }
            | _ -> None)

    /// A session: the exchange's token response plus the retention mode.
    let encodeSession (session: Session) =
        let grant = Protocol.encodeGrantWith session.Grant (Some session.Identity) session.Tenancy

        render (
            objectOf
                [ "retention", Some(String(retentionCode session.Retention))
                  "disclosure", disclosureOf session.Retention ]
        )
        |> fun meta -> $"{{\"grant\":{grant},\"meta\":{meta}}}"

    let decodeSession (text: string) =
        text
        |> JsonRead.object (fun root ->
            match JsonRead.child "grant" root, JsonRead.child "meta" root with
            | Some grant, Some meta ->
                match
                    Protocol.decodeGrant (grant.GetRawText()),
                    JsonRead.string "retention" meta |> Option.bind (fun r -> retentionOf r (JsonRead.string "disclosure" meta)),
                    Protocol.decodeTenancy (grant.GetRawText())
                with
                | Some(grant, Some identity), Some retention, Protocol.NoTenancy ->
                    Some { Grant = grant; Identity = identity; Retention = retention; Tenancy = None }
                | Some(grant, Some identity), Some retention, Protocol.Tenancy view ->
                    Some { Grant = grant; Identity = identity; Retention = retention; Tenancy = Some view }
                // A stored tenancy that does not read is no session: fail closed.
                | _ -> None
            | _ -> None)

    /// The refresh lock's claim: an owner and a lease end. No secret.
    let encodeClaim (claim: LockClaim) =
        render (objectOf [ "owner", Some(String claim.Owner); "expiresAt", Some(String(Protocol.formatInstant claim.ExpiresAt)) ])

    let decodeClaim (text: string) =
        text
        |> JsonRead.object (fun root ->
            match JsonRead.string "owner" root, JsonRead.string "expiresAt" root |> Option.bind Protocol.parseInstant with
            | Some owner, Some expiresAt when owner.Length > 0 -> Some { Owner = owner; ExpiresAt = expiresAt }
            | _ -> None)
