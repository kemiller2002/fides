namespace Fides.Client

open System

/// The cross-tab refresh lock as the client runs it against the origin's
/// shared storage (FID-SES-003). The decisions are `RefreshLock`'s; this only
/// reads, writes and waits.
module CrossTab =
    let private read (ports: ClientPorts) (lockKey: string) =
        async {
            let! text = ports.DeviceStorage.Read lockKey
            return text |> Option.bind Codec.decodeClaim
        }

    /// Claims the refresh lock, or gives up after the timing's attempts.
    /// Browser storage has no compare-and-swap: see `RefreshLock`.
    let acquire (ports: ClientPorts) (timing: RefreshLockTiming) (lockKey: string) =
        async {
            let owner = ports.RandomBytes 16 |> Array.map (fun b -> b.ToString "x2") |> String.concat ""
            let wait (span: TimeSpan) = if span > TimeSpan.Zero then Async.Sleep span else async { () }

            let rec attempt (n: int) =
                async {
                    let! stored = read ports lockKey

                    let! won =
                        async {
                            match RefreshLock.standing timing (ports.Now()) stored with
                            | RefreshLock.Held -> return false
                            | RefreshLock.Free ->
                                do! ports.DeviceStorage.Write lockKey (Codec.encodeClaim (RefreshLock.claim timing owner (ports.Now())))
                                do! wait timing.Settle
                                let! after = read ports lockKey
                                return RefreshLock.holds owner (ports.Now()) after
                        }

                    if won then
                        return Some owner
                    elif n >= timing.Attempts then
                        return None
                    else
                        do! wait timing.Poll
                        return! attempt (n + 1)
                }

            return! attempt 1
        }

    /// Removes the claim only while it is still this tab's; the read and the
    /// removal are not atomic, which the lease bounds.
    let release (ports: ClientPorts) (lockKey: string) (owner: string) =
        async {
            match! read ports lockKey with
            | Some claim when claim.Owner = owner -> do! ports.DeviceStorage.Remove lockKey
            | _ -> ()
        }
