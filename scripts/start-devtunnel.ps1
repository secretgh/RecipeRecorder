<#
.SYNOPSIS
    Exposes the local RecipeRecorder API through a persistent Dev Tunnel.

.DESCRIPTION
    Signs in if needed, creates the tunnel on first run (reusing it afterwards so the public URL
    stays the same), forwards the API's plain-HTTP dev port, and starts hosting.
    Leave the window open while testing. Paste the printed https://...devtunnels.ms URL into the
    app's Config page.

    Start the API first (the "http" or "https" launch profile) so there is something to forward to.
    See docs/v2/dev-tunnels.md for what this does and the security implications.

.PARAMETER Port
    Local port to forward. Default 5135, the API's http profile in launchSettings.json.

.PARAMETER Name
    Tunnel name. Default "reciperecorder".

.PARAMETER Private
    Require a Microsoft/GitHub sign-in to reach the tunnel. The Android app cannot sign in,
    so use this only for testing in a desktop browser.

.PARAMETER GitHub
    Sign in with a GitHub account instead of a Microsoft account.
#>
param(
    [int]    $Port   = 5135,
    [string] $Name   = "reciperecorder",
    [switch] $Private,
    [switch] $GitHub
)

# Native commands write status text to stderr. Under "Stop", Windows PowerShell 5.1 turns that
# into a terminating error, so we keep the default and check results ourselves.
$ErrorActionPreference = "Continue"

function Invoke-DevTunnel {
    <# Runs devtunnel, returns its exit code and combined output as text. Never throws. #>
    param([Parameter(Mandatory)][string[]] $Arguments)

    $lines = & devtunnel @Arguments 2>&1 | ForEach-Object { "$_" }
    [pscustomobject]@{
        ExitCode = $LASTEXITCODE
        Output   = ($lines -join "`n")
    }
}

function Stop-Script([string] $Message) {
    Write-Host ""
    Write-Host $Message -ForegroundColor Red
    exit 1
}

# --- 1. CLI present ---------------------------------------------------------------------------
if (-not (Get-Command devtunnel -ErrorAction SilentlyContinue)) {
    Write-Host "The devtunnel CLI was not found on PATH." -ForegroundColor Yellow
    Write-Host "Install it with:  winget install Microsoft.devtunnel"
    Write-Host "Then open a NEW terminal (PATH is read at start-up) and run this script again."
    exit 1
}

# --- 2. Signed in -----------------------------------------------------------------------------
# 'devtunnel user show' exits 0 even when logged out, so read its text instead of its exit code.
$user = Invoke-DevTunnel @("user", "show")
if ($user.Output -match "Not logged in") {
    Write-Host "Not signed in to Dev Tunnels. Starting sign-in..."
    if ($GitHub) { & devtunnel user login --github } else { & devtunnel user login }
    if ($LASTEXITCODE -ne 0) { Stop-Script "Sign-in failed or was cancelled." }

    $user = Invoke-DevTunnel @("user", "show")
    if ($user.Output -match "Not logged in") { Stop-Script "Still not signed in after login." }
}

# --- 3. Tunnel exists (create once) -----------------------------------------------------------
$tunnelId = $Name
$show = Invoke-DevTunnel @("show", $Name)

if ($show.ExitCode -ne 0) {
    if ($show.Output -match "Login required") {
        Stop-Script "Login required. Run 'devtunnel user login' and try again."
    }

    Write-Host "Creating tunnel '$Name'..."
    # --origin-header unchanged: by default the tunnel rewrites the Origin header to
    # http(s)://localhost, which makes the API's CORS policy reject the web app. The MAUI app is
    # not a browser and is unaffected either way.
    $createArgs = @("create", $Name, "--origin-header", "unchanged")
    if (-not $Private) { $createArgs += "--allow-anonymous" }

    $create = Invoke-DevTunnel $createArgs
    if ($create.ExitCode -ne 0) {
        Write-Host $create.Output
        Stop-Script "Could not create the tunnel."
    }

    # The service may append a cluster suffix to the ID (for example "reciperecorder.use").
    if ($create.Output -match "Tunnel ID\s*:\s*(\S+)") { $tunnelId = $Matches[1] }
    Write-Host "Created tunnel '$tunnelId'."
}
else {
    if ($show.Output -match "Tunnel ID\s*:\s*(\S+)") { $tunnelId = $Matches[1] }
    Write-Host "Using existing tunnel '$tunnelId'."
}

# --- 4. Port forwarded ------------------------------------------------------------------------
$ports = Invoke-DevTunnel @("port", "list", $tunnelId)
if ($ports.ExitCode -ne 0 -or $ports.Output -notmatch "(?<!\d)$Port(?!\d)") {
    Write-Host "Forwarding port $Port (http)..."
    $add = Invoke-DevTunnel @("port", "create", $tunnelId, "-p", "$Port", "--protocol", "http")
    if ($add.ExitCode -ne 0) {
        Write-Host $add.Output
        Stop-Script "Could not add port $Port."
    }
}

# --- 5. Host ----------------------------------------------------------------------------------
if (-not $Private) {
    Write-Host ""
    Write-Host "WARNING: this tunnel allows anonymous access. Anyone with the URL can call the API," -ForegroundColor Yellow
    Write-Host "including delete endpoints. Stop this script (Ctrl+C) when you finish testing." -ForegroundColor Yellow
}

Write-Host ""
Write-Host "Hosting '$tunnelId'. Copy the 'Connect via browser' URL below into the app's Config page."
Write-Host "(Start the API first, or requests through the tunnel will fail.)"
Write-Host ""
& devtunnel host $tunnelId
