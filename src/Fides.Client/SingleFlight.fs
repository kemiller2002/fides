namespace Fides.Client

open System.Threading.Tasks

/// At most one piece of work at a time, even across threads (FID-SES-003, the
/// per-tab half): the first caller runs it, everyone else awaits the same
/// result, and the next caller after it ends starts afresh.
module SingleFlight =
    let create<'a> () : Async<'a> -> Async<'a> =
        let gate = obj ()
        let mutable running: Task<'a> option = None

        fun work ->
            async {
                let claim =
                    lock gate (fun () ->
                        match running with
                        | Some existing -> Choice2Of2 existing
                        | None ->
                            let completion = TaskCompletionSource<'a>()
                            running <- Some completion.Task
                            Choice1Of2 completion)

                match claim with
                | Choice2Of2 existing -> return! Async.AwaitTask existing
                | Choice1Of2 completion ->
                    let! outcome = work |> Async.Catch
                    lock gate (fun () -> running <- None)

                    match outcome with
                    | Choice1Of2 result ->
                        completion.SetResult result
                        return result
                    | Choice2Of2 error ->
                        completion.SetException error
                        return raise error
            }
