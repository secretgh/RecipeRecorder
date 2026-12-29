# v2 — Dev Tunnels and API Connection Settings

**Related code:**
`Application/Interfaces/IApiSettings.cs`, `Application/ApiUrl.cs`, `Application/Services/RecipeAppService.cs`,
`SharedComponents/Services/LocalStorageApiSettings.cs`, `Maui/PreferencesApiSettings.cs`,
`SharedComponents/Pages/Config/Config.razor`, `scripts/start-devtunnel.ps1`

---

> **MAUI app update:** the MAUI app now works from its own database on the phone and no longer needs the API or a tunnel for normal use. A tunnel (or other route to the API) is only needed while you use the **Sync** tab. On the phone, the Config page card is called "Sync Server" and its URL is used only for sync. Everything below still describes how the URL and tunnel work. See [phone-database-and-sync.md](./phone-database-and-sync.md). The web app is unchanged and still calls the API for everything.
## The problem

Both clients (the Blazor web app and the MAUI app) call the REST API over HTTP. During development the API runs on the PC at `https://localhost:7187`.

`localhost` always means "this device". On an Android phone or emulator it points at the phone, not the PC, so every request fails. The app needs a way to reach the PC's API from another device, and a way to change the address without rebuilding.

---

## What a Dev Tunnel is

A Dev Tunnel is a Microsoft service that gives a port on your PC a public HTTPS address. It is built into Visual Studio and has a command line tool, `devtunnel`.

### How it works

```
Phone / emulator / any browser
        │  HTTPS request to https://abc123-5135.euw.devtunnels.ms/api/recipes
        ▼
Dev Tunnels relay (Microsoft, public internet)
        ▲  persistent outbound connection opened by your PC
        │
Your PC: devtunnel host  ──►  http://localhost:5135  (RecipeRecorder.API)
```

1. Your PC runs `devtunnel host`. It opens an **outbound** connection to the Dev Tunnels service. Nothing on your PC listens for incoming internet traffic, so no router port forwarding or firewall rule is needed.
2. The service assigns a URL of the form `https://<tunnel-id>-<port>.<region>.devtunnels.ms`.
3. When a request arrives at that URL, the service sends it down the open connection to your PC. The tunnel client hands it to the local port and returns the response the same way.
4. The service terminates TLS with a certificate the phone already trusts. The app therefore needs no certificate workarounds, which is the main reason to use a tunnel instead of a LAN address.

### Properties that matter here

| Property | Meaning |
|---|---|
| Persistent tunnel | The URL stays the same across restarts, so the app's saved URL keeps working. A temporary tunnel gets a new URL every run. |
| Access control | `private` (default, needs the owner's Microsoft or GitHub sign-in), `organization`, or `anonymous` (anyone with the URL). |
| Browser warning page | For anonymous tunnels, browsers see a "you are about to visit a tunneled site" page on first visit. Sending the header `X-Tunnel-Skip-AntiPhishing-Page: true` skips it for API calls. |
| Account | Creating a tunnel needs a Microsoft or GitHub account. Free use has usage limits. |
| Lifetime | The tunnel only carries traffic while `devtunnel host` (or Visual Studio) is running. |

---

## How we use it in RecipeRecorder

The tunnel is only a transport. The application code never mentions tunnels. It only knows "the API base URL", and that URL is configurable.

### 1. The API base URL is a setting

`IApiSettings` (Application layer) stores the URL. Each host supplies its own storage:

| Host | Class | Storage | Default URL |
|---|---|---|---|
| Blazor web | `LocalStorageApiSettings` | Browser localStorage (`rr_api_base_url`) | `https://localhost:7187/` |
| MAUI | `PreferencesApiSettings` | MAUI `Preferences` (native storage) | Android: `https://10.0.2.2:7187/`, otherwise `https://localhost:7187/` |

`10.0.2.2` is the Android emulator's alias for the host PC's loopback. It does not work on a physical phone.

### 2. The URL is read on every request

`RecipeAppService` calls `IApiSettings.GetBaseAddressAsync()` before each request and builds an absolute URI. It does not set `HttpClient.BaseAddress`, because that property cannot change after the first request. A URL saved on the Config page therefore applies to the next call, with no restart. `RecipeAppService` also sends `X-Tunnel-Skip-AntiPhishing-Page: true` on every request. Servers other than Dev Tunnels ignore it.

### 3. The Config page reads, writes and tests it

`/config` → **API Connection**:

- **Save** validates the text with `ApiUrl.TryNormalize` (must be absolute `http` or `https`; a trailing slash is added; query and fragment are dropped) and stores it through `IApiSettings`.
- **Reset** (the arrow button) clears the saved value and returns to the host's default.
- **Test Connection** sends `GET {url}api/recipes` to the URL **currently typed in the box**, whether or not it is saved, with a 10-second timeout. It reports the HTTP status or the error, so you can try a URL before saving it.
- The About card shows which URL is in use and whether it is the default.

### 4. The API accepts tunnel traffic

- The tunnel forwards to the API's **plain HTTP** dev port (`5135`, the `http` profile in `launchSettings.json`). Public traffic is still HTTPS, because the service handles TLS.
- `Program.cs` skips `UseHttpsRedirection()` in the Development environment. Without that, requests arriving on port 5135 would get a redirect to `https://localhost:7187`, which a phone cannot follow. Production still redirects.
- CORS rules are unchanged, but the tunnel affects them. CORS only applies to browsers (the web app). The MAUI app uses a native `HttpClient`, sends no `Origin` header, and is not affected. By default a tunnel **rewrites the `Origin` header to `http(s)://localhost`** before forwarding, so the API's CORS list (which allows `https://localhost:7063`) would reject the web app's calls. Creating the tunnel with `--origin-header unchanged` keeps the real origin. `scripts/start-devtunnel.ps1` does this. A tunnel created some other way (such as the Visual Studio dialog) may need the same setting if you want the web app to call it.

---

## Setup

### Option A: Visual Studio (simplest)

1. Run the API with the `http` or `https` launch profile.
2. In the top toolbar, open the debug target dropdown → **Dev Tunnels** → **Create A Tunnel**.
3. Choose a name, **Persistent**, and Access **Public** (anonymous). Select the API project's tunnel.
4. Start debugging. Visual Studio prints the tunnel URL in the Output window.

### Option B: command line

```powershell
winget install Microsoft.devtunnel          # once
.\scripts\start-devtunnel.ps1               # signs in, creates the tunnel once, hosts it
```

The script:

1. Checks the `devtunnel` CLI is on PATH (open a **new** terminal after installing, since PATH is read at start-up).
2. Signs you in if needed. It reads the text of `devtunnel user show`, because that command exits 0 even when logged out. Use `-GitHub` to sign in with GitHub instead of a Microsoft account.
3. Creates the tunnel once (anonymous, `--origin-header unchanged`) and reuses it afterwards, so the URL stays the same.
4. Forwards port `5135` (use `-Port` to change it) and starts hosting. Use `-Name` to change the tunnel name, or `-Private` to require sign-in (the Android app cannot sign in, so that only suits a desktop browser).

> The script's logic was tested against a simulated CLI in Windows PowerShell 5.1 and against the real CLI's logged-out output. It has not been run through a full real sign-in, tunnel creation and hosting session. If a step fails, the script prints the CLI's own message. You can then run that `devtunnel` command by hand, or use Option A.

### Point the app at the tunnel

1. Open the app → **Config** → **API Connection**.
2. Paste the tunnel URL (for example `https://abc123-5135.euw.devtunnels.ms/`).
3. Press **Test Connection**. Expect "Connected. N recipe(s) found."
4. Press **Save**.

---

## Scenarios

| Scenario | API URL | Notes |
|---|---|---|
| Web app in a PC browser | `https://localhost:7187/` (default) | No tunnel needed. |
| Android emulator | `https://10.0.2.2:7187/` | The API's dev certificate is not trusted on Android, so requests fail with an SSL error. Use a tunnel instead, or the plain-HTTP port with cleartext traffic enabled in the debug build. |
| Physical Android phone | Tunnel URL | Works on any network, including mobile data. |
| Web app testing the tunnel | Tunnel URL | Confirms the tunnel works before trying the phone. |

---

## Security

An anonymous tunnel exposes the API to anyone who has the URL, and the API has no authentication. That includes `DELETE /api/recipes/{id}` and the ingredient merge endpoint, and it reaches your development database.

- Run the tunnel only while testing, and stop it afterwards.
- Do not post the URL anywhere.
- The URL is hard to guess but is not a secret in a strong sense.
- A safer variant is a private tunnel plus an access token (`devtunnel token <tunnel> --scopes connect`) sent as an `X-Tunnel-Authorization: tunnel <token>` header. The app does not support that yet. Adding authentication to the API would remove the need for it.

---

## Troubleshooting

| Symptom | Likely cause |
|---|---|
| Test Connection: "Timed out after 10 seconds" | The API or `devtunnel host` is not running. |
| HTTP 502 or 504 from the tunnel | The tunnel is up but the API is not listening on the forwarded port. Start the API. |
| HTTP 401 or a sign-in page | The tunnel is private, not anonymous. |
| HTML warning page instead of JSON | The skip header did not reach the tunnel. Check you are on a build that includes it. |
| SSL or certificate error on the emulator | You are using `https://10.0.2.2` with the untrusted dev certificate. Use a tunnel. |
| Web app shows "Failed to fetch" for a tunnel URL | A CORS or network failure. If the tunnel was not created with `--origin-header unchanged`, it rewrites `Origin` to `http(s)://localhost` and the API's CORS list rejects it. Recreate the tunnel with that option (the script does). |
| Old URL still used after Save | Check the About card for the URL in use. |
