# Vprint installer for Windows.
#
#   irm https://raw.githubusercontent.com/sachindaksh01/vprint/main/install.ps1 | iex
#
# Downloads the newest Vprint setup from GitHub Releases, checks its SHA-256 against the
# checksum published beside it, and installs it for the current user (no administrator
# rights needed). Nothing else is changed on the computer.
#
# Options, set before running:  $env:VPRINT_WIZARD = 1   show the normal setup window
#                               $env:VPRINT_VERSION = '0.2.1'   install that version
#                               $env:VPRINT_NO_RUN = 1   download and verify only

function Install-Vprint {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    $repo = 'sachindaksh01/vprint'
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        if ($env:OS -ne 'Windows_NT') { throw 'This installer is for Windows.' }
        if (-not [Environment]::Is64BitOperatingSystem) { throw 'Vprint needs 64-bit Windows.' }

        Write-Host ''
        Write-Host 'Vprint installer' -ForegroundColor Cyan

        # the newest release: releases/latest forwards to releases/tag/<tag> (no API, no request limit)
        if ($env:VPRINT_VERSION) {
            $tag = 'v' + $env:VPRINT_VERSION.TrimStart('v', 'V')
        } else {
            $req = [Net.HttpWebRequest]::Create("https://github.com/$repo/releases/latest")
            $req.AllowAutoRedirect = $false
            $req.UserAgent = 'Vprint-install'
            $res = $req.GetResponse()
            $loc = $res.Headers['Location']
            $res.Close()
            if (-not $loc -or $loc -notmatch '/releases/tag/([^/]+)$') { throw 'No Vprint release has been published yet.' }
            $tag = $Matches[1]
        }
        $ver = $tag.TrimStart('v', 'V')
        $name = "Vprint_${ver}_x64-setup.exe"
        $url = "https://github.com/$repo/releases/download/$tag/$name"

        $dir = Join-Path ([IO.Path]::GetTempPath()) 'vprint-install'
        New-Item -ItemType Directory -Force $dir | Out-Null
        $setup = Join-Path $dir $name
        Write-Host "Downloading Vprint $ver ..."
        $wc = New-Object Net.WebClient
        $wc.Headers.Add('User-Agent', 'Vprint-install')
        try { $wc.DownloadFile($url, $setup) }
        catch { throw "Vprint $ver could not be downloaded. Check the internet connection and that this version exists." }
        $want = ($wc.DownloadString("$url.sha256").Trim() -split '\s+')[0].ToLower()
        $got = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLower()
        if ($want -notmatch '^[0-9a-f]{64}$') { throw 'The published checksum could not be read.' }
        if ($got -ne $want) {
            Remove-Item $setup -Force -ErrorAction SilentlyContinue
            throw 'The download does not match its published checksum, so it was not installed. Try again.'
        }
        Write-Host "Checksum OK ($($got.Substring(0, 12))...)" -ForegroundColor DarkGray

        if ($env:VPRINT_NO_RUN) {
            Write-Host "Verified only: $setup" -ForegroundColor Yellow
            return
        }
        if ($env:VPRINT_WIZARD) {
            Write-Host 'Starting the setup window ...'
            Start-Process $setup -Wait
        } else {
            Write-Host 'Installing ...'
            Start-Process $setup -ArgumentList '/S' -Wait
        }
        Remove-Item $setup -Force -ErrorAction SilentlyContinue

        $exe = Join-Path $env:LOCALAPPDATA 'Vprint\unikit-desktop.exe'
        Write-Host "Vprint $ver is installed. Find it in the Start menu." -ForegroundColor Green
        if (-not $env:VPRINT_WIZARD -and (Test-Path $exe)) { Start-Process $exe }
    } catch {
        Write-Host ''
        Write-Host "Vprint could not be installed: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host "You can also download the setup from https://github.com/$repo/releases/latest"
    }
}

Install-Vprint
