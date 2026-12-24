#!/usr/bin/env bash
# Instala el runner de GitHub Actions en el contenedor del laboratorio (etiqueta: laboratorio).
# Uso: bash instalar-runner.sh <usuario/repo> <token de registro>
set -euo pipefail
REPO="$1"; TOKEN="$2"
V=2.339.1
SHA=54f810059f43463d2caf9d57fec2fc04fab8f57fd207c6d77be57ff7f07ba11f
[[ "$(uname -m)" = x86_64 ]] || { echo "Arquitectura no prevista: $(uname -m)"; exit 1; }
if [[ "$(id -u)" = 0 ]]; then export RUNNER_ALLOW_RUNASROOT=1; fi

mkdir -p "$HOME/actions-runner"; cd "$HOME/actions-runner"
if [[ ! -x ./config.sh ]]; then
  curl --proto '=https' -fL -o runner.tar.gz "https://github.com/actions/runner/releases/download/v$V/actions-runner-linux-x64-$V.tar.gz"
  echo "$SHA  runner.tar.gz" | sha256sum -c -
  tar -xzf runner.tar.gz && rm runner.tar.gz
fi
if [[ "$(id -u)" = 0 ]]; then ./bin/installdependencies.sh || true; fi
./config.sh --unattended --replace --url "https://github.com/$REPO" --token "$TOKEN" --name "$(hostname)" --labels laboratorio
nohup ./run.sh >runner.log 2>&1 </dev/null &
sleep 8; cat runner.log
echo "Runner instalado en $(hostname). Log: ~/actions-runner/runner.log"
