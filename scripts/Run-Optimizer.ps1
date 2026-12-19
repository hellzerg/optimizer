#requires -Version 5.1

$ErrorActionPreference = 'Stop'

try {
    # GitHub requires modern TLS.
    [Net.ServicePointManager]::SecurityProtocol =
        [Net.ServicePointManager]::SecurityProtocol -bor
        [Net.SecurityProtocolType]::Tls12

    $repository = 'hellzerg/optimizer'
    $releaseUri = "https://api.github.com/repos/$repository/releases/latest"

    $headers = @{
        Accept = 'application/vnd.github+json'
        'User-Agent' = 'Optimizer-Bootstrap'
        'X-GitHub-Api-Version' = '2022-11-28'
    }

    Write-Host 'Checking for the latest Optimizer release...' -ForegroundColor Cyan

    $release = Invoke-RestMethod `
        -Uri $releaseUri `
        -Headers $headers `
        -ErrorAction Stop

    # Select the actual application executable, never source archives.
    $exeAssets = @(
        $release.assets | Where-Object {
            $_.state -eq 'uploaded' -and
            $_.name -like 'Optimizer*.exe'
        }
    )

    $asset = $exeAssets |
        Where-Object { $_.name -ceq 'Optimizer.exe' } |
        Select-Object -First 1

    if (-not $asset) {
        $versionedAssets = @(
            $exeAssets | Where-Object {
                $_.name -match '^Optimizer-[0-9]+(\.[0-9]+)*\.exe$'
            }
        )

        if ($versionedAssets.Count -ne 1) {
            throw 'Could not identify a unique Optimizer executable in the latest release.'
        }

        $asset = $versionedAssets[0]
    }

    # Require GitHub's published SHA-256 digest.
    if ($asset.digest -notmatch '^sha256:([a-fA-F0-9]{64})$') {
        throw 'The release does not provide a valid SHA-256 digest. Download aborted.'
    }

    $expectedHash = $Matches[1].ToUpperInvariant()

    $downloadUri = [Uri]$asset.browser_download_url

    if ($downloadUri.Scheme -ne 'https' -or
        $downloadUri.Host -ne 'github.com') {
        throw 'Unexpected release download URL.'
    }

    # Use a versioned, per-user cache. No administrator access needed.
    $version = $release.tag_name -replace '[^a-zA-Z0-9._-]', '_'
    $cacheName = "$version-$($expectedHash.Substring(0, 12))"

    $installDirectory = Join-Path `
        $env:LOCALAPPDATA `
        "Optimizer\Launcher\$cacheName"

    New-Item -ItemType Directory -Path $installDirectory -Force |
        Out-Null

    $exePath = Join-Path $installDirectory $asset.name

    # Reuse an already verified executable.
    $existingValid = $false

    if (Test-Path -LiteralPath $exePath -PathType Leaf) {
        $existingHash = (Get-FileHash $exePath -Algorithm SHA256).Hash
        $existingValid = $existingHash -eq $expectedHash
    }

    if (-not $existingValid) {
        $tempPath = "$exePath.$PID.download"

        try {
            Write-Host "Downloading Optimizer $($release.tag_name)..." -ForegroundColor Cyan

            $request = @{
                Uri = $asset.browser_download_url
                OutFile = $tempPath
                ErrorAction = 'Stop'
            }

            # Required for Windows PowerShell 5.1.
            if ($PSVersionTable.PSVersion.Major -lt 6) {
                $request.UseBasicParsing = $true
            }

            Invoke-WebRequest @request

            $actualHash = (Get-FileHash $tempPath -Algorithm SHA256).Hash

            if ($actualHash -ne $expectedHash) {
                throw 'SHA-256 verification failed. Download rejected.'
            }

            Move-Item -LiteralPath $tempPath -Destination $exePath -Force
        }
        finally {
            Remove-Item -LiteralPath $tempPath -Force -ErrorAction SilentlyContinue
        }
    }

    Write-Host "Launching Optimizer $($release.tag_name)..." -ForegroundColor Green

    Start-Process -FilePath $exePath -WorkingDirectory $installDirectory
}
catch {
    Write-Host "Optimizer launcher failed: $($_.Exception.Message)" -ForegroundColor Red
    throw
}
