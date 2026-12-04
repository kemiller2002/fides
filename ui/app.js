// The composition root of the Fides screens (WI-0031): mechanism only.
// It starts the .NET WebAssembly engine, hands it this tab's record from
// session storage and stores what the engine returns, as opaque text it
// never reads, and starts the Limen kernel with the focus and schedule
// packs. Every decision is in the F# engine (src/Fides.UI).
import { BrowserKernel } from "./vendor/limen/index.js";
import { focusCapability } from "./vendor/limen/capabilities/focus/index.js";
import { scheduleCapability } from "./vendor/limen/capabilities/schedule/index.js";
import { decodeEngineResponse } from "./vendor/limen/hosts/dotnet-wasm-transport.js";

const tabKey = "fides.ui.tab";

const readTab = () => {
  try { return sessionStorage.getItem(tabKey) ?? ""; } catch { return ""; }
};

const writeTab = (text) => {
  try {
    if (text === "") sessionStorage.removeItem(tabKey);
    else sessionStorage.setItem(tabKey, text);
  } catch { /* storage unavailable: a sign-in then fails safely at the callback */ }
};

class FidesTransport {
  #exports = null;

  async start() {
    const { dotnet } = await import("./_framework/dotnet.js");
    const runtime = await dotnet.withDiagnosticTracing(false).create();
    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    this.#exports = exports.FidesUi;
    this.#exports.Restore(readTab());
  }

  async dispatch(message) {
    const response = this.#exports.Dispatch(JSON.stringify(message));
    writeTab(this.#exports.Snapshot());
    return decodeEngineResponse(response, "The Fides engine");
  }
}

const startup = document.getElementById("fides-startup");
const kernel = new BrowserKernel(new FidesTransport(), document, undefined, {
  capabilities: [focusCapability(), scheduleCapability()],
  requireHandshake: true,
});

// A page whose engine never started keeps nothing of its address but the
// path: on the callback, the code and state leave the address bar and the
// history entry even when the runtime fails to load or is refused.
const failed = () => {
  startup?.setAttribute("data-forma-state", "failed");
  if (location.search !== "" || location.hash !== "") history.replaceState(null, "", location.pathname);
};

kernel.start().then(() => { if (kernel.status !== "running") failed(); }, failed);
