#!/bin/bash
# NexusAI Setup Script - Linux/macOS
set -e

CYAN='\033[0;36m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
RED='\033[0;31m'
MAGENTA='\033[0;35m'
NC='\033[0m' # No Color

echo -e "${CYAN}"
cat << 'EOF'
 ███╗   ██╗███████╗██╗  ██╗██╗   ██╗███████╗ █████╗ ██╗
 ████╗  ██║██╔════╝╚██╗██╔╝██║   ██║██╔════╝██╔══██╗██║
 ██╔██╗ ██║█████╗   ╚███╔╝ ██║   ██║███████╗███████║██║
 ██║╚██╗██║██╔══╝   ██╔██╗ ██║   ██║╚════██║██╔══██║██║
 ██║ ╚████║███████╗██╔╝ ██╗╚██████╔╝███████║██║  ██║██║
 ╚═╝  ╚═══╝╚══════╝╚═╝  ╚═╝ ╚═════╝ ╚══════╝╚═╝  ╚═╝╚═╝
EOF
echo -e "${NC}"

# ─── Prerequisites ─────────────────────────────────────

echo -e "\n${CYAN}═══ Checking Prerequisites ═══${NC}"

# Check .NET
if command -v dotnet &> /dev/null; then
    DOTNET_VER=$(dotnet --version)
    echo -e "${GREEN}✓ .NET: $DOTNET_VER${NC}"
else
    echo -e "${RED}✗ .NET SDK not found. Install .NET 11 Preview.${NC}"
    exit 1
fi

# Check Docker
if command -v docker &> /dev/null; then
    DOCKER_VER=$(docker --version)
    echo -e "${GREEN}✓ Docker: $DOCKER_VER${NC}"
else
    echo -e "${YELLOW}⚠ Docker not found. Infrastructure won't start automatically.${NC}"
fi

# Check Ollama
if curl -s http://localhost:11434/api/tags &> /dev/null; then
    echo -e "${GREEN}✓ Ollama is running${NC}"
else
    echo -e "${YELLOW}⚠ Ollama not responding. Start with: ollama serve${NC}"
fi

# ─── Start Infrastructure ──────────────────────────────

echo -e "\n${CYAN}═══ Starting Docker Infrastructure ═══${NC}"
if command -v docker &> /dev/null; then
    cd docker
    docker compose up -d --wait
    echo -e "${GREEN}✓ Infrastructure started${NC}"
    cd ..
fi

# ─── Pull Ollama Models ────────────────────────────────

echo -e "\n${CYAN}═══ Pulling Ollama Models ═══${NC}"
if command -v ollama &> /dev/null; then
    ollama pull llama3.2 && echo -e "${GREEN}✓ llama3.2 ready${NC}"
    ollama pull nomic-embed-text && echo -e "${GREEN}✓ nomic-embed-text ready${NC}"

    echo -n "Build custom omni-nexus-v1 model? (y/N): "
    read -r BUILD_CUSTOM
    if [ "$BUILD_CUSTOM" = "y" ]; then
        ollama create omni-nexus-v1 -f config/Modelfile
        echo -e "${GREEN}✓ Custom model built${NC}"
    fi
fi

# ─── Create Sandbox ────────────────────────────────────

SANDBOX_PATH="$HOME/nexusai-sandbox"
mkdir -p "$SANDBOX_PATH/workspace" "$SANDBOX_PATH/uploads"
echo -e "${GREEN}✓ Sandbox: $SANDBOX_PATH${NC}"

# ─── Build & Test ──────────────────────────────────────

echo -e "\n${CYAN}═══ Building Solution ═══${NC}"
dotnet restore NexusAI.sln
dotnet build NexusAI.sln --configuration Debug --no-restore
echo -e "${GREEN}✓ Build successful${NC}"

echo -e "\n${CYAN}Running unit tests...${NC}"
dotnet test tests/NexusAI.UnitTests --no-build --verbosity minimal
echo -e "${GREEN}✓ Tests complete${NC}"

# ─── Summary ───────────────────────────────────────────

echo -e "\n${CYAN}═══════════════════════════════════${NC}"
echo -e "${CYAN}  NEXUSAI PLATFORM READY 🚀${NC}"
echo -e "${CYAN}═══════════════════════════════════${NC}\n"
echo -e "Start API:    ${YELLOW}cd src/NexusAI.Api && dotnet run${NC}"
echo -e "Start Blazor: ${YELLOW}cd src/NexusAI.Blazor && dotnet run${NC}"
echo -e ""
echo -e "API/Docs:   ${GREEN}http://localhost:5000/scalar/v1${NC}"
echo -e "Blazor UI:  ${GREEN}http://localhost:5001${NC}"
echo -e "Health:     ${GREEN}http://localhost:5000/health${NC}"
echo -e "Jaeger:     ${GREEN}http://localhost:16686${NC}"
echo -e "Grafana:    ${GREEN}http://localhost:3000${NC}"
echo -e ""
echo -e "${MAGENTA}Happy hacking!${NC}\n"
