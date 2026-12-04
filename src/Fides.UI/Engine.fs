/// The Fides screens as a Limen engine (FID-UX-002..010, FID-UX-015): pure
/// state, transitions and projection. Every clock read and every random byte
/// arrives as `Inputs` from the edge (Dispatch.fs), so `handle` is a pure
/// function of its arguments (Limen design rule 2.4).
module Fides.UI.Engine

open System
open Fides
open Fides.Client
open Limen.Contract
open Limen.Contract.Core
open Limen.Guest
open Limen.Routing

/// What the edge supplies with each message.
type Inputs =
    { Now: DateTimeOffset
      /// At least 69 cryptographically random bytes: 64 for a sign-in's state
      /// and PKCE verifier, 5 for a support reference.
      Entropy: byte array }

/// The screen inventory (UI-REQUIREMENTS-AND-SCREENS.md section 2).
[<RequireQualifiedAccess>]
type Screen =
    /// Before the configuration has loaded: the pre-runtime start-up screen.
    | Starting
    /// S1.
    | Landing
    /// S2, with the provider address the sign-in link goes to.
    | SignIn of authorizeUrl: string
    /// S3.
    | Redirecting
    /// S4: the callback exchange is running; no application content.
    | Callback
    /// S5..S10.
    | Problem of Problem * Reference
    /// The reference application's signed-in page, with the S13 warning.
    | Account of warning: TimeSpan option
    /// S11.
    | SigningOut
    /// S12; a reference when the provider did not confirm the revocation.
    | SignedOut of revocationFailed: Reference option

/// What this tab must keep across the navigation to the provider and back:
/// the pending sign-in and the route to return to. The edge stores it in the
/// tab's session storage, never in local storage.
type TabRecord =
    { Pending: PendingSignIn option
      ReturnTo: string option }

module TabRecord =
    let empty = { Pending = None; ReturnTo = None }

type private Awaiting =
    | Configuration
    | Token of requestedAt: DateTimeOffset * returnTo: string option
    | Revocation
    /// A lifetime check for the session that signed in at this instant.
    | LifetimeCheck of signedInAt: DateTimeOffset
    | Ignored

type Model =
    private
        { Configuration: UiConfiguration option
          Screen: Screen
          Tab: TabRecord
          Session: Session option
          Location: string
          PageQuery: string
          Next: int
          Awaiting: Map<string, Awaiting>
          /// Increases on every screen change; the focus request names it, so a
          /// request made for a replaced screen is answered Stale, not performed.
          Generation: int
          Compatible: bool }

let initial (tab: TabRecord) =
    { Configuration = None
      Screen = Screen.Starting
      Tab = tab
      Session = None
      Location = "/"
      PageQuery = ""
      Next = 1
      Awaiting = Map.empty
      Generation = 0
      Compatible = true }

let screen (model: Model) = model.Screen
let tab (model: Model) = model.Tab
let isSignedIn (model: Model) = model.Session.IsSome

/// The Fides configuration file, served at the root of the origin beside the page.
let configurationUrl = "/fides-ui.json"

/// The capabilities the engine requires: focus to move to each new screen's
/// heading (FID-UX-009) and schedule for the session-lifetime warning
/// (FID-UX-015).
let private focusOffer : CapabilityOffer =
    { Id = CapabilityId Focus.Contract.Unit
      Version = Focus.Contract.Version
      Fingerprint = Focus.Contract.Fingerprint }

let private scheduleOffer : CapabilityOffer =
    { Id = CapabilityId Schedule.Contract.Unit
      Version = Schedule.Contract.Version
      Fingerprint = Schedule.Contract.Fingerprint }

let requirements : Handshake.Requirements =
    { Handshake.coreOnly with Required = [ focusOffer; scheduleOffer ] }

// ---------------------------------------------------------------- lifetime

/// Where a session stands against the application's maximum lifetime.
[<RequireQualifiedAccess>]
type Lifetime =
    /// No warning yet; look again after this long.
    | Fresh of checkAgainIn: TimeSpan
    /// Inside the warning window; it ends after this long.
    | Warning of remaining: TimeSpan
    | Ended

/// The longest single Schedule delay a browser timer honours.
let private longestTimer = TimeSpan.FromMilliseconds(float Int32.MaxValue)

let lifetime (maxLifetime: TimeSpan) (warnBefore: TimeSpan) (signedInAt: DateTimeOffset) (now: DateTimeOffset) =
    let ends = signedInAt + maxLifetime
    let warnAt = ends - warnBefore

    if now >= ends then Lifetime.Ended
    elif now >= warnAt then Lifetime.Warning(ends - now)
    else Lifetime.Fresh(min (warnAt - now) longestTimer)

// ---------------------------------------------------------------- effects

let private nextId (model: Model) =
    let id = "c" + string model.Next
    id, { model with Next = model.Next + 1 }

let private await (kind: Awaiting) (model: Model) =
    let id, model = nextId model
    CorrelationId id, { model with Awaiting = model.Awaiting.Add(id, kind) }

let private http (id: CorrelationId) (method: HttpMethod) (url: string) (body: string option) (timeout: TimeSpan) =
    EffectRequest.Http
        { CorrelationId = id
          Method = method
          Url = url
          Headers = body |> Option.map (fun _ -> Map [ "Content-Type", "application/json" ])
          Body = body
          TimeoutMs = int64 timeout.TotalMilliseconds
          Response = None
          ResponseHeaders = None
          Credentials = None
          Xsrf = None }

let private capability (id: CorrelationId) (offer: CapabilityOffer) (request: string) =
    EffectRequest.Capability
        { CorrelationId = id
          Capability = offer.Id
          Version = offer.Version
          Request = RawJson request }

let private replace (id: CorrelationId) (location: string) =
    EffectRequest.Navigation(NavigationEffectRequest.Replace(id, location))

let private push (id: CorrelationId) (location: string) =
    EffectRequest.Navigation(NavigationEffectRequest.Push(id, location))

/// A Limen location's routed form ("/path?query").
let private routed (location: BrowserLocation) =
    Location.ofBrowser LocationMode.Path { Origin = location.Origin; Path = location.Path; Query = location.Query; Hash = location.Hash }

let private queryPairs (query: string) =
    let body = if query.StartsWith "?" then query.Substring 1 else query

    body.Split('&', StringSplitOptions.RemoveEmptyEntries)
    |> Array.map (fun pair ->
        let at = pair.IndexOf '='
        let decode (text: string) = Uri.UnescapeDataString(text.Replace('+', ' '))

        if at < 0 then decode pair, "" else decode (pair.Substring(0, at)), decode (pair.Substring(at + 1)))
    |> List.ofArray

// ---------------------------------------------------------------- transitions

/// Moves to a screen. A new screen gets a new generation, and the heading of
/// the screen the projection mounts receives focus (FID-UX-009).
let private show (screen: Screen) (model: Model) = { model with Screen = screen; Generation = model.Generation + 1 }

let private problem (inputs: Inputs) (cause: Cause) (model: Model) =
    show (Screen.Problem(Problem.ofCause cause, Reference.ofEntropy inputs.Entropy[64..68])) model

/// S2: a fresh pending sign-in for this tab, and the provider address the
/// sign-in link goes to by top-level navigation (FID-UX-013).
let private signInScreen (inputs: Inputs) (returnTo: string option) (model: Model) =
    match model.Configuration with
    | None -> model, []
    | Some configuration ->
        let pending, url = SignIn.start configuration.Client (UiConfiguration.provider configuration) MemoryOnly inputs.Entropy[0..63] inputs.Now
        show (Screen.SignIn url) { model with Tab = { Pending = Some pending; ReturnTo = returnTo } }, []

let private lifetimeCheck (inputs: Inputs) (model: Model) =
    match model.Configuration, model.Session with
    | Some { MaxLifetime = Some maxLifetime; WarnBefore = warnBefore }, Some session ->
        let signedInAt = session.Identity.AuthenticatedAt |> Option.defaultValue inputs.Now

        match lifetime maxLifetime warnBefore signedInAt inputs.Now with
        | Lifetime.Ended -> problem inputs Cause.SessionExpired { model with Session = None }, []
        | Lifetime.Warning remaining ->
            let id, model = await (LifetimeCheck signedInAt) model
            let screen = match model.Screen with Screen.Account _ -> Screen.Account(Some remaining) | other -> other
            { model with Screen = screen }, [ capability id scheduleOffer (Schedule.Codec.serializeScheduleRequest(Limen.Contract.Schedule.Types.ScheduleRequest.Timeout(int64 (ceil remaining.TotalMilliseconds)))) ]
        | Lifetime.Fresh wait ->
            let id, model = await (LifetimeCheck signedInAt) model
            model, [ capability id scheduleOffer (Schedule.Codec.serializeScheduleRequest(Limen.Contract.Schedule.Types.ScheduleRequest.Timeout(int64 (ceil wait.TotalMilliseconds)))) ]
    | _ -> model, []

/// Enters a routed location.
let private enter (inputs: Inputs) (location: string) (query: string) (model: Model) =
    let model = { model with Location = location; PageQuery = query }

    match model.Configuration with
    | None -> model, []
    | Some configuration ->
        match Routes.place model.Session.IsSome location with
        | Place.Landing
        | Place.Unknown -> show Screen.Landing model, []
        | Place.SignIn returnTo when location.StartsWith "/sign-in" -> signInScreen inputs returnTo model
        // A guarded route seen while signed out: the address becomes the
        // sign-in route carrying the target, replacing the guarded one.
        | Place.SignIn returnTo ->
            let signIn = Routes.signInLocation returnTo
            let id, model = await Ignored { model with Location = signIn }
            let model, effects = signInScreen inputs returnTo model
            model, replace id signIn :: effects
        | Place.Account -> show (Screen.Account None) model, []
        | Place.Callback ->
            let pending, returnTo = model.Tab.Pending, model.Tab.ReturnTo
            // The pending sign-in is consumed whatever the answer, so a
            // callback can never be replayed, and code and state leave the
            // address bar at once. The route to return to stays until the
            // sign-in succeeds, so a failure can still lead back to it.
            let model = { model with Tab = { TabRecord.empty with ReturnTo = returnTo } }
            let cleanId, model = await Ignored model

            match SignIn.callback configuration.Client pending (queryPairs query) inputs.Now with
            | SignIn.Refuse outcome ->
                let cause = Cause.ofCallback outcome |> Option.defaultValue Cause.Unrecognized
                problem inputs cause model, [ replace cleanId "/auth/callback" ]
            | SignIn.Exchange request ->
                let id, model = await (Token(inputs.Now, returnTo)) model

                show Screen.Callback model,
                [ replace cleanId "/auth/callback"
                  http id HttpMethod.Post (configuration.Exchange + Protocol.TokenPath) (Some(Protocol.encodeTokenRequest request)) configuration.Timeout ]

/// The callback's exchange answered.
let private tokenAnswered (inputs: Inputs) (requestedAt: DateTimeOffset) (returnTo: string option) (outcome: EffectOutcome) (model: Model) =
    let failed cause = problem inputs cause model, []

    match outcome with
    | EffectOutcome.Success(status, RawJson body, _) ->
        match SignIn.completed MemoryOnly requestedAt (Responded { Status = int status; Body = body }) with
        | Error refusal -> failed (Cause.Refused refusal)
        | Ok session ->
            let target = Routes.resume true returnTo
            let model = { model with Session = Some session; Tab = TabRecord.empty }
            let id, model = await Ignored model
            let model, effects = enter inputs target "" model
            let model, timers = lifetimeCheck inputs model
            model, (replace id target :: effects) @ timers
    | EffectOutcome.OutcomeUnknown OutcomeUnknownReason.TimeoutAfterDispatch -> failed Cause.TimedOut
    | EffectOutcome.OutcomeUnknown OutcomeUnknownReason.ConnectionLost
    | EffectOutcome.Failure _
    | EffectOutcome.Cancelled -> failed Cause.TransportFailed

/// The events the page may send: a closed vocabulary (Limen rule 2.6).
let events =
    [ "go-to-sign-in"; "sign-in"; "sign-in-again"; "try-again"; "return-to-start"; "sign-out"; "reauthenticate" ]

/// Asks for the configuration file; until it answers the start-up screen shows.
let private loadConfiguration (model: Model) =
    let id, model = await Configuration model
    model, [ http id HttpMethod.Get configurationUrl None (TimeSpan.FromSeconds 15.) ]

/// Where a new sign-in from a problem screen returns: the current route when
/// it is a return target, otherwise the target this tab was carrying.
let private recoveryTarget (model: Model) =
    ReturnTo.capture Routes.table model.Location |> Option.orElse model.Tab.ReturnTo

let private navigateTo (inputs: Inputs) (location: string) (model: Model) =
    let id, model = await Ignored model
    let model, effects = enter inputs location "" model
    model, push id location :: effects

let private signOut (inputs: Inputs) (model: Model) =
    match model.Configuration, model.Session with
    | Some configuration, Some session ->
        let id, model = await Revocation { model with Session = None }

        show Screen.SigningOut model,
        [ http id HttpMethod.Post (configuration.Exchange + Protocol.RevokePath) (Some(SignOutFlow.request configuration.Client session.Grant session.Grant.AccessToken)) configuration.Timeout ]
    | _ -> show (Screen.SignedOut None) { model with Session = None }, []

let private onEvent (inputs: Inputs) (name: string) (model: Model) =
    match name, model.Screen with
    | "go-to-sign-in", Screen.Landing -> navigateTo inputs (Routes.signInLocation None) model
    // The link itself navigates the whole page to the provider; the engine
    // only shows the redirecting screen meanwhile (S3).
    | "sign-in", Screen.SignIn _ -> show Screen.Redirecting model, []
    // On a problem screen only the recovery the projection offers is legal.
    | _, Screen.Problem(problem, _) ->
        let offered recovery = Recovery.forProblem problem model.Session.IsSome |> List.contains recovery

        match name with
        // The configuration never loaded: fetch it again, staying on this route.
        | "try-again" when offered Recovery.TryAgain && model.Configuration.IsNone -> loadConfiguration (show Screen.Starting model)
        | "sign-in-again" when offered Recovery.SignInAgain -> navigateTo inputs (Routes.signInLocation (recoveryTarget model)) model
        | "try-again" when offered Recovery.TryAgain -> navigateTo inputs (Routes.signInLocation (recoveryTarget model)) model
        | "return-to-start" when offered Recovery.ReturnToStart -> navigateTo inputs "/" model
        | "sign-out" when offered Recovery.SignOut -> signOut inputs model
        | _ -> model, []
    | "return-to-start", Screen.SignedOut _ -> navigateTo inputs "/" model
    | "sign-out", Screen.Account _ -> signOut inputs model
    // S13: re-authenticate now, returning to the current route (FID-UX-015).
    | "reauthenticate", Screen.Account _ ->
        let target = ReturnTo.capture Routes.table model.Location
        navigateTo inputs (Routes.signInLocation target) model
    // An event outside the vocabulary, or not legal on this screen, changes nothing.
    | _ -> model, []

let private onResult (inputs: Inputs) (result: EffectResult) (model: Model) =
    let id =
        match result with
        | EffectResult.HttpResult(CorrelationId id, _)
        | EffectResult.StorageResult(CorrelationId id, _)
        | EffectResult.ClipboardResult(CorrelationId id, _)
        | EffectResult.NavigationResult(CorrelationId id, _)
        | EffectResult.CapabilityResult(CorrelationId id, _, _, _) -> id

    match model.Awaiting.TryFind id with
    // An answer the engine is not waiting for is stale: discarded (rule 4.5).
    | None -> model, []
    | Some awaiting ->
        let model = { model with Awaiting = model.Awaiting.Remove id }

        match awaiting, result with
        | Configuration, EffectResult.HttpResult(_, EffectOutcome.Success(200L, RawJson body, _)) ->
            match UiConfiguration.decode body with
            | Some configuration -> enter inputs model.Location model.PageQuery { model with Configuration = Some configuration }
            | None -> problem inputs Cause.Unrecognized model, []
        | Configuration, _ -> problem inputs Cause.TransportFailed model, []
        | Token(requestedAt, returnTo), EffectResult.HttpResult(_, outcome) -> tokenAnswered inputs requestedAt returnTo outcome model
        | Revocation, EffectResult.HttpResult(_, outcome) ->
            let answer =
                match outcome with
                | EffectOutcome.Success(status, RawJson body, _) -> SignOutFlow.answered (Responded { Status = int status; Body = body })
                | _ -> RevocationFailed "transport"

            match answer with
            | RevokedAtProvider
            | NothingToRevoke -> show (Screen.SignedOut None) model, []
            | RevocationFailed _ -> show (Screen.SignedOut(Some(Reference.ofEntropy inputs.Entropy[64..68]))) model, []
        | LifetimeCheck signedInAt, EffectResult.CapabilityResult _ when
            model.Session |> Option.bind (fun s -> s.Identity.AuthenticatedAt) = Some signedInAt
            ->
            lifetimeCheck inputs model
        | _ -> model, []

// ---------------------------------------------------------------- projection

let private text (value: string) = ViewValue.Text value
let private flag (value: bool) = ViewValue.Flag value

let private announcement (model: Model) =
    let application = model.Configuration |> Option.map (fun c -> c.ApplicationName) |> Option.defaultValue "the application"

    match model.Screen with
    | Screen.Starting -> "Starting sign-in"
    | Screen.Landing -> "Fides start page"
    | Screen.SignIn _ -> "Sign in to " + application
    | Screen.Redirecting -> "Taking you to GitHub"
    | Screen.Callback -> "Signing you in"
    | Screen.Problem(problem, _) -> (Copy.problem application model.Session.IsSome problem).Title
    | Screen.Account None -> "Signed in to " + application
    | Screen.Account(Some _) -> "Your session ends soon. Sign in again to keep your place."
    | Screen.SigningOut -> "Signing you out"
    | Screen.SignedOut None -> "You are signed out"
    | Screen.SignedOut(Some _) -> "You are signed out here, but GitHub did not confirm it"

/// The whole view: every key, every time (Limen's projection is total).
let project (model: Model) : ViewState =
    let configuration = model.Configuration
    let read f = configuration |> Option.map f |> Option.defaultValue ""
    let application = read (fun c -> c.ApplicationName)
    let signedIn = model.Session.IsSome

    let problemCopy, problemClass, recoveries, reference =
        match model.Screen with
        | Screen.Problem(problem, reference) ->
            Some(Copy.problem application signedIn problem), FailureClass.code (Problem.failureClass problem), Recovery.forProblem problem signedIn, Reference.text reference
        | Screen.SignedOut(Some reference) -> None, "", [], Reference.text reference
        | _ -> None, "", [], ""

    let has recovery = recoveries |> List.contains recovery

    let warningText =
        match model.Screen with
        | Screen.Account(Some remaining) ->
            let minutes = max 1 (int (ceil remaining.TotalMinutes))
            $"Your session ends in about {minutes} minute" + (if minutes = 1 then "" else "s") + ". Sign in again now to keep your place."
        | _ -> ""

    let identity = model.Session |> Option.map (fun s -> s.Identity)

    Map.ofList
        [ "started", flag (model.Screen <> Screen.Starting)
          "generation", text (string model.Generation)
          "announcement", text (announcement model)
          "screen",
          text (
              match model.Screen with
              | Screen.Starting -> "starting"
              | Screen.Landing -> "landing"
              | Screen.SignIn _ -> "sign-in"
              | Screen.Redirecting -> "redirecting"
              | Screen.Callback -> "callback"
              | Screen.Problem(problem, _) -> Problem.code problem
              | Screen.Account _ -> "account"
              | Screen.SigningOut -> "signing-out"
              | Screen.SignedOut _ -> "signed-out"
          )
          "onLanding", flag (model.Screen = Screen.Landing)
          "onSignIn", flag (match model.Screen with Screen.SignIn _ -> true | _ -> false)
          "onRedirecting", flag (model.Screen = Screen.Redirecting)
          "onCallback", flag (model.Screen = Screen.Callback)
          "onProblem", flag problemCopy.IsSome
          "onAccount", flag (match model.Screen with Screen.Account _ -> true | _ -> false)
          "onSigningOut", flag (model.Screen = Screen.SigningOut)
          "onSignedOut", flag (match model.Screen with Screen.SignedOut _ -> true | _ -> false)
          "applicationName", text application
          "providerHost", text (configuration |> Option.map UiConfiguration.providerHost |> Option.defaultValue "")
          "providerAddress", text (read (fun c -> c.AuthorizeUrl))
          "authorizeUrl", text (match model.Screen with Screen.SignIn url -> url | _ -> "")
          "privacyUrl", text (read (fun c -> c.PrivacyUrl))
          "supportUrl", text (read (fun c -> c.SupportUrl))
          "problemTitle", text (problemCopy |> Option.map (fun c -> c.Title) |> Option.defaultValue "")
          "problemMessage", text (problemCopy |> Option.map (fun c -> c.Message) |> Option.defaultValue "")
          "problemClass", text problemClass
          "hasAccountRecovery", flag (problemCopy |> Option.bind (fun c -> c.AccountRecovery) |> Option.isSome)
          "accountRecovery", text Copy.accountRecovery
          "reference", text reference
          "hasReference", flag (reference <> "")
          "canSignInAgain", flag (has Recovery.SignInAgain)
          "canTryAgain", flag (has Recovery.TryAgain)
          "canSignOut", flag (has Recovery.SignOut)
          "canReturnToStart", flag (has Recovery.ReturnToStart)
          "login", text (identity |> Option.map (fun i -> i.Login) |> Option.defaultValue "")
          "displayName", text (identity |> Option.bind (fun i -> i.Name) |> Option.orElse (identity |> Option.map (fun i -> i.Login)) |> Option.defaultValue "")
          "warning", flag (warningText <> "")
          "warningText", text warningText
          "revocationFailed", flag (match model.Screen with Screen.SignedOut(Some _) -> true | _ -> false) ]

let private focusHeading (id: CorrelationId) (model: Model) =
    capability
        id
        focusOffer
        (Focus.Codec.serializeFocusRequest(
            Limen.Contract.Focus.Types.FocusRequest.Focus(
                { Name = "heading"
                  Key = None
                  Generation = Some(string model.Generation) },
                false
            )
        ))

let private respond (before: Model) (model: Model, effects: EffectRequest list) handshake =
    // Focus follows every screen change, in the same response as the
    // projection that mounts the new heading.
    let model, effects =
        if model.Generation <> before.Generation && model.Screen <> Screen.Starting then
            let id, model = await Ignored model
            model, effects @ [ focusHeading id model ]
        else
            model, effects

    model,
    { View = project model
      Effects = effects
      Cancellations = []
      Handshake = handshake }

/// One transition: the model after the message, and the response to send.
let handle (inputs: Inputs) (model: Model) (message: BrowserToEngineMessage) : Model * EngineToBrowserMessage =
    if inputs.Entropy.Length < 69 then
        invalidArg (nameof inputs) "the edge must supply 69 random bytes"

    if not model.Compatible then
        respond model (model, []) None
    else
        match message with
        | BrowserToEngineMessage.Initialize(_, location, offer) ->
            match Handshake.answer offer requirements with
            | EngineHandshake.Accepted _ as accepted ->
                let place = routed location
                let model, load = loadConfiguration { model with Location = place; PageQuery = location.Query }
                // A callback's code and state leave the address bar in the
                // first response, whatever the configuration then does; the
                // model keeps the query to complete or refuse the callback.
                let model, clean =
                    if location.Query.Length > 1 && Routes.place false place = Place.Callback then
                        let id, model = await Ignored model
                        model, [ replace id "/auth/callback" ]
                    else
                        model, []

                respond model (model, clean @ load) (Some accepted)
            | EngineHandshake.Rejected _ as rejected -> respond model ({ model with Compatible = false }, []) (Some rejected)
        | BrowserToEngineMessage.Event semanticEvent -> respond model (onEvent inputs semanticEvent.Name model) None
        | BrowserToEngineMessage.EffectResult result -> respond model (onResult inputs result model) None
        | BrowserToEngineMessage.LocationChanged location ->
            // Back and forward are adopted, never answered with another push.
            if model.Configuration.IsSome then respond model (enter inputs (routed location) location.Query model) None
            else respond model ({ model with Location = routed location; PageQuery = location.Query }, []) None
        | BrowserToEngineMessage.CapabilityFact _ -> respond model (model, []) None
