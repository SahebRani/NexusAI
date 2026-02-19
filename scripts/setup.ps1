#!/usr/bin/env pwsh
# NexusAI Setup Script
# Automates the complete setup of the NexusAI development environment

param(
    [switch]$SkipOllama,
    [switch]$SkipDocker,
    [switch]$SkipBuild,
    [string]$OllamaUrl = "http://localhost:11434"
)

$ErrorActionPreference = "Stop"

function Write-Neon {
    param([string]$Message, [string]$Color = "Cyan")
    Write-Host $Message -ForegroundColor $Color
}

function Write-Section {
    param([string]$Title)
    Write-Host ""
    Write-Host "══════════════════════════════════════" -ForegroundColor DarkCyan
    Write-Host "  $Title" -ForegroundColor Cyan
    Write-Host "══════════════════════════════════════" -ForegroundColor DarkCyan
}

Write-Host @"
 ███╗   ██╗███████╗██╗  ██╗██╗   ██╗███████╗ █████╗ ██╗
 ████╗  ██║██╔════╝╚██╗██╔╝██║   ██║██╔════╝██╔══██╗██║
 ██╔██╗ ██║█████╗   ╚███╔╝ ██║   ██║███████╗███████║██║
 ██║╚██╗██║██╔══╝   ██╔██╗ ██║   ██║╚════██║██╔══██║██║
 ██║ ╚████║███████╗██╔╝ ██╗╚██████╔╝███████║██║  ██║██║
 ╚═╝  ╚═══╝╚══════╝╚═╝  ╚═╝ ╚═════╝ ╚══════╝╚═╝  ╚═╝╚═╝
                   SETUP SCRIPT v1.0
"@ -ForegroundColor Cyan

# ─── Prerequisites Check ───────────────────────────────────────────────────

Write-Section "Checking Prerequisites"

# Check .NET 11
try {
    $dotnetVer = dotnet --version 2>&1
    if ($dotnetVer -match "11\.") {
        Write-Neon "✓ .NET 11: $dotnetVer" "Green"
    } else {
        Write-Neon "⚠ .NET version: $dotnetVer (expected 11.x)" "Yellow"
        Write-Neon "  Download from: https://dotnet.microsoft.com/en-us/download/dotnet/11.0" "Yellow"
    }
} catch {
    Write-Neon "✗ .NET SDK not found. Please install .NET 11 Preview." "Red"
    exit 1
}

# Check Docker
if (-not $SkipDocker) {
    try {
        $dockerVer = docker --version 2>&1
        Write-Neon "✓ Docker: $dockerVer" "Green"
    } catch {
        Write-Neon "✗ Docker not found. Install Docker Desktop." "Red"
        exit 1
    }
}

# Check Ollama
if (-not $SkipOllama) {
    try {
        $response = Invoke-RestMethod -Uri "$OllamaUrl/api/tags" -TimeoutSec 5
        Write-Neon "✓ Ollama is running at $OllamaUrl" "Green"
    } catch {
        Write-Neon "✗ Ollama not responding at $OllamaUrl" "Red"
        Write-Neon "  Start Ollama: ollama serve" "Yellow"
        Write-Neon "  Or install from: https://ollama.com" "Yellow"

        $choice = Read-Host "Continue without Ollama? (y/N)"
        if ($choice -ne 'y') { exit 1 }
    }
}

# ─── Start Infrastructure ────────────────────────────────────────────────────

if (-not $SkipDocker) {
    Write-Section "Starting Docker Infrastructure"

    Set-Location docker

    Write-Neon "Starting PostgreSQL, Redis, Jaeger, Prometheus, Grafana..." "Cyan"
    docker compose up -d --wait

    if ($LASTEXITCODE -ne 0) {
        Write-Neon "✗ Docker Compose failed." "Red"
        exit 1
    }

    Write-Neon "✓ Infrastructure started." "Green"
    Start-Sleep -Seconds 3
    Set-Location ..
}

# ─── Pull Ollama Models ──────────────────────────────────────────────────────

if (-not $SkipOllama) {
    Write-Section "Pulling Ollama Models"

    $models = @("llama3.2", "nomic-embed-text")
    foreach ($model in $models) {
        Write-Neon "Pulling $model..." "Cyan"
        ollama pull $model
        if ($LASTEXITCODE -eq 0) {
            Write-Neon "✓ $model ready." "Green"
        } else {
            Write-Neon "⚠ Failed to pull $model." "Yellow"
        }
    }

    # Build custom model
    $buildCustom = Read-Host "Build custom omni-nexus-v1 model? (y/N)"
    if ($buildCustom -eq 'y') {
        Write-Neon "Building omni-nexus-v1..." "Cyan"
        ollama create omni-nexus-v1 -f config/Modelfile
        if ($LASTEXITCODE -eq 0) {
            Write-Neon "✓ Custom model built." "Green"
        }
    }
}

# ─── Create Sandbox Directory ────────────────────────────────────────────────

Write-Section "Setting Up Filesystem Sandbox"

$sandboxPath = Join-Path $env:USERPROFILE "nexusai-sandbox"
if (-not (Test-Path $sandboxPath)) {
    New-Item -ItemType Directory -Path $sandboxPath | Out-Null
    New-Item -ItemType Directory -Path "$sandboxPath/workspace" | Out-Null
    New-Item -ItemType Directory -Path "$sandboxPath/uploads" | Out-Null
    Write-Neon "✓ Sandbox created: $sandboxPath" "Green"
} else {
    Write-Neon "✓ Sandbox exists: $sandboxPath" "Green"
}

# ─── Build Solution ──────────────────────────────────────────────────────────

if (-not $SkipBuild) {
    Write-Section "Building Solution"

    dotnet restore NexusAI.sln
    if ($LASTEXITCODE -ne 0) { Write-Neon "✗ Restore failed." "Red"; exit 1 }

    dotnet build NexusAI.sln --configuration Debug --no-restore
    if ($LASTEXITCODE -eq 0) {
        Write-Neon "✓ Build successful." "Green"
    } else {
        Write-Neon "✗ Build failed. Check the output above." "Red"
        exit 1
    }

    # Run tests
    Write-Neon "Running unit tests..." "Cyan"
    dotnet test tests/NexusAI.UnitTests --no-build --verbosity minimal
    if ($LASTEXITCODE -eq 0) {
        Write-Neon "✓ All tests passed." "Green"
    } else {
        Write-Neon "⚠ Some tests failed. Check output above." "Yellow"
    }
}

# ─── Final Summary ───────────────────────────────────────────────────────────

Write-Section "Setup Complete!"

Write-Host ""
Write-Neon "NEXUSAI PLATFORM READY" "Cyan"
Write-Host ""
Write-Host "  Start the API:        " -NoNewline; Write-Neon "cd src/NexusAI.Api && dotnet run" "Yellow"
Write-Host "  Start Blazor client:  " -NoNewline; Write-Neon "cd src/NexusAI.Blazor && dotnet run" "Yellow"
Write-Host ""
Write-Host "  API / Scalar UI:      " -NoNewline; Write-Neon "http://localhost:5000/scalar/v1" "Green"
Write-Host "  Blazor UI:            " -NoNewline; Write-Neon "http://localhost:5001" "Green"
Write-Host "  Health check:         " -NoNewline; Write-Neon "http://localhost:5000/health" "Green"
Write-Host "  Jaeger Tracing:       " -NoNewline; Write-Neon "http://localhost:16686" "Green"
Write-Host "  Grafana:              " -NoNewline; Write-Neon "http://localhost:3000 (admin / nexusai_grafana_2026)" "Green"
Write-Host ""
Write-Neon "Happy hacking! 🚀" "Magenta"
Write-Host ""
