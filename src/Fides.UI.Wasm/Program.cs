// The .NET WebAssembly exports for the Fides screens' F# engine: one Limen
// message in, one out, plus the tab record the host keeps in session storage
// as opaque text. Marshalling only; every decision is in Fides.UI.

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

return;

[SupportedOSPlatform("browser")]
public static partial class FidesUi
{
    [JSExport]
    internal static void Restore(string tab) => Fides.UI.Dispatch.restore(tab);

    [JSExport]
    internal static string Dispatch(string messageJson) => Fides.UI.Dispatch.handle(messageJson);

    [JSExport]
    internal static string Snapshot() => Fides.UI.Dispatch.snapshot();
}
