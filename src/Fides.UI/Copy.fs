namespace Fides.UI

/// What each screen says, in plain language (FID-UX-007), with the wording
/// rules of FID-UX-010: an authentication failure asks the person to sign in
/// and never says "not permitted"; a denial says what is not allowed and never
/// offers signing in again as the fix; an outage says it is temporary and not
/// their fault. No text here ever carries a code, token or provider message.
module Copy =
    type Text =
        { Title: string
          Message: string
          /// The GitHub account-recovery sentence (FID-IDN-008), where it applies.
          AccountRecovery: string option }

    let accountRecovery =
        "If you cannot sign in to GitHub itself, recover your account with GitHub. Fides cannot recover it for you."

    let problem (application: string) (signedIn: bool) =
        function
        | Problem.SignInFailed ->
            { Title = "Sign-in could not be completed"
              Message = "Something interrupted the sign-in, so nothing was shared. Start again to sign in to " + application + "."
              AccountRecovery = Some accountRecovery }
        | Problem.SignInCancelled ->
            { Title = "Sign-in cancelled"
              Message = "You did not authorize " + application + " on GitHub, so nothing was shared. Sign in again if you meant to continue."
              AccountRecovery = None }
        | Problem.NotPermitted ->
            { Title = "You do not have access"
              Message =
                (if signedIn then "You are signed in, but your GitHub account does not have access to this part of "
                 else "GitHub recognised you, but your account does not have access to ")
                + application
                + ". Ask the person who manages "
                + application
                + " to give your account access."
              AccountRecovery = None }
        | Problem.ServiceUnavailable ->
            { Title = "Sign-in is unavailable right now"
              Message = "GitHub or the sign-in service is not responding. This is not caused by anything you did. Try again in a few minutes."
              AccountRecovery = None }
        | Problem.SessionExpired ->
            { Title = "Your session ended"
              Message = "For your security, sessions end after a while. Sign in again to return to where you were."
              AccountRecovery = None }
        | Problem.SessionRevoked ->
            { Title = "You were signed out"
              Message = "Your access was removed, or you signed out somewhere else. Sign in again to continue."
              AccountRecovery = Some accountRecovery }

    let recoveryLabel =
        function
        | Recovery.SignInAgain -> "Sign in again"
        | Recovery.TryAgain -> "Try again"
        | Recovery.SignOut -> "Sign out"
        | Recovery.ReturnToStart -> "Go to the start page"
