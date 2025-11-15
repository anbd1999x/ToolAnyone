# AnyoneAuto Selenium + MetaMask

This console project boots a ChromeDriver session with the MetaMask browser extension preloaded so you can build end-to-end automation around onboarding, wallet interactions, and dApp flows.

## Prerequisites

- .NET 9 SDK
- Google Chrome installed (ChromeDriver package pinned to a build compatible with Chrome < 137)
- MetaMask extension package either as a `.crx` file (packed) or an unpacked extension directory

## Configuration

All settings live in `appsettings.json`:

```json
{
  "MetaMask": {
    "ExtensionLocation": "crx/13.4.0_0.crx",
    "ExtensionId": "<extension-id>",
    "UserDataDirectory": "chrome-user-data",
    "DefaultTimeoutSeconds": 20,
    "AutoImportWallet": false,
    "SecretRecoveryPhrase": "word1 word2 word3 ...",
    "WalletPassword": "use-a-strong-password"
  }
}
```

- `ExtensionLocation` (**required**) points to the MetaMask `.crx` bundle or unpacked folder that contains `manifest.json`. The repo includes a placeholder at `crx/13.4.0_0.crx`; replace it with the real MetaMask build before running so `ChromeOptions.AddExtension(...)` can load it.
- `ExtensionId` (optional) defaults to `nkbihfbeogaeaoehlefnkodbefgpgknn`. When you sideload a packed extension Chrome usually assigns a new ID (open `chrome://extensions` in developer mode and copy the value shown for MetaMask).
- `UserDataDirectory` (optional) controls where Chrome stores its profile so wallet state persists across runs. Relative paths are resolved from the application directory and created automatically.
- `DefaultTimeoutSeconds` (optional) tunes Selenium wait defaults used during onboarding.
- `AutoImportWallet` toggles the scripted wallet import flow from the reference article. Set it to `true` only if you provide the seed phrase and password below.
- `SecretRecoveryPhrase` and `WalletPassword` supply the credentials used during the automated onboarding. Leave them blank (and keep `AutoImportWallet` set to `false`) if you prefer to finish the steps manually.
- If you see a 'cannot unzip' session error, make sure the file at `ExtensionLocation` is a real MetaMask CRX (header 'Cr24') or point to the unpacked extension directory instead of the placeholder.

You can also override any setting via environment variables (`MetaMask__ExtensionLocation`, etc.) thanks to the generic host configuration pipeline.

## Project layout

- `Configuration/MetaMaskOptions.cs` - strongly-typed options bound from configuration.
- `Models/MetaMaskConfig.cs` - validated runtime configuration used by automation services.
- `Services/MetaMaskConfigProvider.cs` - builds the final config, expands paths, and caches it for reuse.
- `Services/MetaMaskAutomation.cs` - encapsulates ChromeDriver creation, onboarding, and MetaMask navigation routines.

## Running the launcher

```powershell
# From the repo root
dotnet run --project AnyoneAuto.Selenium
```

The program will:

1. Bind `MetaMaskOptions` from `appsettings.json` (and environment overrides).
2. Create a Chrome user profile in the configured `UserDataDirectory`.
3. Start Chrome with MetaMask loaded via `ChromeOptions.AddExtension`/`--load-extension`.
4. Navigate to the MetaMask popup (`popup.html`), mirroring the article's flow.
5. Optionally import a wallet automatically by replaying the "Get Started" onboarding sequence when `AutoImportWallet` is enabled.

Press Enter in the console to close the browser once you are done.

## Extending the flow

- Add Selenium interactions to `MetaMaskAutomation` or new services to drive additional onboarding and dApp workflows.
- Use `IWebDriver` wait helpers (`WebDriverWait`) to synchronise with MetaMask UI updates instead of relying on `Thread.Sleep`, following the article's guidance but with more resilient waits.
- Once the wallet is unlocked, navigate to your dApp and continue scripting user journeys end-to-end.
