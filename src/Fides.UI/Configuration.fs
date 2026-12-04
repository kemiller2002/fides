namespace Fides.UI

open System
open Fides
open Fides.Client

/// How an application sets up the Fides screens. Nothing here is secret: it is
/// served to the page as a static file and read with an Http effect.
type UiConfiguration =
    { Client: ClientConfiguration
      /// The application's name as people know it.
      ApplicationName: string
      /// The exchange's origin, without a trailing slash (`https://auth.example`).
      Exchange: string
      /// The provider's real authorization address, shown to the person (FID-UX-013).
      AuthorizeUrl: string
      PrivacyUrl: string
      SupportUrl: string
      /// How long a wait may last before the flow moves to S8 (FID-REL-009).
      Timeout: TimeSpan
      /// The application's maximum session lifetime (FID-SES-001), if any.
      MaxLifetime: TimeSpan option
      /// How long before the maximum lifetime the warning appears (FID-UX-015).
      WarnBefore: TimeSpan }

module UiConfiguration =
    let private seconds name element =
        JsonRead.int64 name element |> Option.filter (fun s -> s > 0L) |> Option.map (float >> TimeSpan.FromSeconds)

    let private absoluteHttps (text: string) =
        match Uri.TryCreate(text, UriKind.Absolute) with
        | true, NonNull uri -> uri.Scheme = Uri.UriSchemeHttps || (uri.Scheme = Uri.UriSchemeHttp && uri.IsLoopback)
        | _ -> false

    /// Reads the configuration file. Every address must be absolute https
    /// (http only on loopback, for local tests); anything else is refused.
    let decode (text: string) : UiConfiguration option =
        text
        |> JsonRead.object (fun root ->
            let read name = JsonRead.string name root

            match read "application", read "applicationName", read "clientId", read "redirectUri", read "exchange", read "authorizeUrl", read "privacyUrl", read "supportUrl" with
            | Some application, Some name, Some clientId, Some redirect, Some exchange, Some authorize, Some privacy, Some support when
                [ redirect; exchange; authorize; privacy; support ] |> List.forall absoluteHttps
                ->
                Some
                    { Client =
                        { Application = application
                          Provider = GitHub.id
                          ClientId = clientId
                          RedirectUri = redirect }
                      ApplicationName = name
                      Exchange = exchange.TrimEnd '/'
                      AuthorizeUrl = authorize
                      PrivacyUrl = privacy
                      SupportUrl = support
                      Timeout = seconds "timeoutSeconds" root |> Option.defaultValue (TimeSpan.FromSeconds 15.)
                      MaxLifetime = seconds "maxLifetimeSeconds" root
                      WarnBefore = seconds "warnBeforeSeconds" root |> Option.defaultValue (TimeSpan.FromMinutes 5.) }
            | _ -> None)

    /// The provider built from the configured authorization address.
    let provider (configuration: UiConfiguration) =
        GitHub.provider { GitHub.githubDotCom with AuthorizeUrl = configuration.AuthorizeUrl }

    /// The provider's host, as shown to the person ("github.com").
    let providerHost (configuration: UiConfiguration) =
        Uri(configuration.AuthorizeUrl).Authority
