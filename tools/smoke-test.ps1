#Requires -Version 7.0
<#
.SYNOPSIS
    Extracts a packaged AirGlance archive, launches it once and asserts that a
    first frame was presented.

.DESCRIPTION
    Packaging is not a launch test. This script unpacks the artifact the release
    workflow just built, runs the packaged binary with
    "--bench=startup <image>", and fails unless the process exits 0 and prints a
    first_frame_ms value. It extracts to a temporary directory, so the release
    archive itself is never modified.

    The archive may be a Windows or macOS zip (the macOS one contains
    AirGlance.app) or a Linux tar.gz. On Linux the binary is started through
    xvfb-run, because the runner has no display; the workflow installs Xvfb.

.PARAMETER Archive
    Path to AirGlance-*-win-*.zip, AirGlance-*-osx-*.zip or
    AirGlance-*-linux-*.tar.gz.

.PARAMETER Image
    Image passed to --bench=startup. Defaults to tests/Assets/orientation-1.jpg
    in this repository.

.PARAMETER TimeoutSeconds
    How long the packaged app may run before the smoke test fails. Defaults to
    120.

.EXAMPLE
    ./tools/smoke-test.ps1 -Archive artifacts/AirGlance-0.8.1-win-x64.zip

.EXAMPLE
    ./tools/smoke-test.ps1 -Archive artifacts/AirGlance-0.8.1-osx-arm64.zip -TimeoutSeconds 180
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Archive,

    [string]$Image,

    [ValidateRange(10, 900)]
    [int]$TimeoutSeconds = 120
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))

function Resolve-InputPath {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path
    )

    if (-not [IO.Path]::IsPathRooted($Path)) {
        $Path = Join-Path (Get-Location).Path $Path
    }

    return [IO.Path]::GetFullPath($Path)
}

$archivePath = Resolve-InputPath -Path $Archive
if (-not (Test-Path -LiteralPath $archivePath -PathType Leaf)) {
    throw "Archive not found: '$archivePath'."
}

if ([string]::IsNullOrWhiteSpace($Image)) {
    $Image = Join-Path $repoRoot "tests/Assets/orientation-1.jpg"
}

$imagePath = Resolve-InputPath -Path $Image
if (-not (Test-Path -LiteralPath $imagePath -PathType Leaf)) {
    throw "Smoke-test image not found: '$imagePath'."
}

$binaryRelativePath = "AirGlance"
if ($IsWindows) {
    $binaryRelativePath = "AirGlance.exe"
}
elseif ($IsMacOS) {
    $binaryRelativePath = "AirGlance.app/Contents/MacOS/AirGlance"
}

$extractRoot = Join-Path ([IO.Path]::GetTempPath()) ("airglance-smoke-" + [guid]::NewGuid().ToString("N"))

Write-Output "AirGlance packaged smoke test"
Write-Output ("  Archive: {0}" -f $archivePath)
Write-Output ("  Image:   {0}" -f $imagePath)
Write-Output ("  Host:    {0} {1}" -f [Environment]::OSVersion.VersionString, [Runtime.InteropServices.RuntimeInformation]::OSArchitecture)
Write-Output ""

try {
    New-Item -ItemType Directory -Path $extractRoot -Force | Out-Null

    if ($archivePath.EndsWith(".tar.gz", [StringComparison]::OrdinalIgnoreCase)) {
        & tar -xzf "$archivePath" -C "$extractRoot"
        if ($LASTEXITCODE -ne 0) {
            throw "tar failed with exit code $LASTEXITCODE while extracting '$archivePath'."
        }
    }
    else {
        Expand-Archive -LiteralPath $archivePath -DestinationPath $extractRoot -Force
    }

    $binaryPath = Join-Path $extractRoot $binaryRelativePath
    if (-not (Test-Path -LiteralPath $binaryPath -PathType Leaf)) {
        $listing = (Get-ChildItem -LiteralPath $extractRoot -Force | Select-Object -First 20 -ExpandProperty Name) -join ", "
        throw "The archive does not contain '$binaryRelativePath'. Extracted: $listing"
    }

    if (-not $IsWindows) {
        & chmod 0755 "$binaryPath"
        if ($LASTEXITCODE -ne 0) {
            throw "chmod failed with exit code $LASTEXITCODE."
        }
    }

    $launcher = $binaryPath
    $launchArguments = @("--bench=startup", $imagePath)
    if ($IsLinux) {
        $xvfbRun = Get-Command xvfb-run -ErrorAction SilentlyContinue
        if ($null -eq $xvfbRun) {
            throw "xvfb-run was not found. The Linux smoke test needs a display server: install the 'xvfb' package."
        }
        $launcher = $xvfbRun.Source
        $launchArguments = @("-a", $binaryPath, "--bench=startup", $imagePath)
    }

    Write-Output ("  Binary:  {0}" -f $binaryPath)
    if ($launcher -ne $binaryPath) {
        Write-Output ("  Launcher: {0}" -f $launcher)
    }
    Write-Output ""

    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $launcher
    $startInfo.WorkingDirectory = Split-Path -Parent $binaryPath
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    foreach ($argument in $launchArguments) {
        $startInfo.ArgumentList.Add($argument)
    }

    $process = [Diagnostics.Process]::Start($startInfo)
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $timedOut = $false

    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        $timedOut = $true
        try {
            $process.Kill($true)
        }
        catch {
            # The process may have exited between the timeout and Kill().
        }
        [void]$process.WaitForExit(5000)
    }

    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    $exitCode = -1
    if ($process.HasExited) {
        $exitCode = $process.ExitCode
    }
    $process.Dispose()

    $metrics = [ordered]@{}
    $errors = @()
    foreach ($line in ($stdout -split "\r?\n")) {
        $trimmed = $line.Trim()
        if ($trimmed -match '^(?<name>first_window_ms|first_frame_ms|decode_ms|image_mp|peak_ws_mb)=(?<value>-?[0-9]+(?:\.[0-9]+)?)$') {
            $metrics[$matches["name"]] = $matches["value"]
        }
        elseif ($trimmed -match '^error=(?<message>.*)$') {
            $errors += $matches["message"]
        }
    }

    if ($metrics.Count -gt 0) {
        Write-Output "Reported metrics:"
        foreach ($name in $metrics.Keys) {
            Write-Output ("  {0} = {1}" -f $name, $metrics[$name])
        }
        Write-Output ""
    }

    $problems = @()
    if ($timedOut) {
        $problems += "the packaged app did not exit within $TimeoutSeconds s"
    }
    if ($timedOut -eq $false -and $exitCode -ne 0) {
        $problems += "the packaged app exited with code $exitCode"
    }
    if ($errors.Count -gt 0) {
        $problems += ($errors -join "; ")
    }
    if (-not $metrics.Contains("first_frame_ms")) {
        $problems += "first_frame_ms was not reported"
    }
    if (-not $metrics.Contains("first_window_ms")) {
        $problems += "first_window_ms was not reported"
    }

    if ($problems.Count -gt 0) {
        if (-not [string]::IsNullOrWhiteSpace($stdout)) {
            Write-Output "stdout:"
            Write-Output $stdout.Trim()
        }
        if (-not [string]::IsNullOrWhiteSpace($stderr)) {
            Write-Output "stderr:"
            Write-Output $stderr.Trim()
        }
        throw ("Packaged smoke test failed: " + ($problems -join "; "))
    }

    $summaryPath = $env:GITHUB_STEP_SUMMARY
    if (-not [string]::IsNullOrWhiteSpace($summaryPath)) {
        @(
            "### Packaged smoke test: $(Split-Path -Leaf $archivePath)",
            "",
            "| Metric | Value |",
            "| --- | --- |",
            "| first_window_ms | $($metrics['first_window_ms']) |",
            "| first_frame_ms | $($metrics['first_frame_ms']) |",
            "| decode_ms | $($metrics['decode_ms']) |",
            "| image_mp | $($metrics['image_mp']) |",
            "| peak_ws_mb | $($metrics['peak_ws_mb']) |"
        ) | Out-File -FilePath $summaryPath -Append -Encoding utf8
    }

    Write-Output "Packaged smoke test passed: the archived app launched and presented a first frame."
    exit 0
}
finally {
    if (Test-Path -LiteralPath $extractRoot) {
        Remove-Item -LiteralPath $extractRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
