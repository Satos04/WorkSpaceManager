#!/usr/bin/env bash
# "Producción" en el contenedor del laboratorio: BookingService como proceso, sin Docker.
# Uso: prod.sh desplegar <paquete.tar.gz> <version> | rollback | start | stop | status | check
set -euo pipefail
PROD="${PROD_DIR:-$HOME/prod}"
PUERTO="${PROD_PORT:-5002}"
URL="http://127.0.0.1:$PUERTO"
mkdir -p "$PROD/releases"

actual()   { cat "$PROD/actual" 2>/dev/null || true; }
anterior() { cat "$PROD/anterior" 2>/dev/null || true; }
check()    { curl -fsS --max-time 5 "$URL/health/live" >/dev/null 2>&1; }

vivo() { [[ -f "$PROD/pid" ]] && kill -0 "$(cat "$PROD/pid")" 2>/dev/null; }

stop() {
  if vivo; then
    kill "$(cat "$PROD/pid")" 2>/dev/null || true
    for _ in $(seq 20); do vivo || break; sleep 0.5; done
    if vivo; then kill -9 "$(cat "$PROD/pid")" || true; fi
  fi
  rm -f "$PROD/pid"
}

start() {
  local v dir; v="$(actual)"; dir="$PROD/releases/$v"
  [[ -n "$v" ]] && [[ -d "$dir" ]] || { echo "No hay versión que arrancar"; return 1; }
  stop
  # RUNNER_TRACKING_ID vacío: evita que el runner mate el servicio al acabar el job
  ( cd "$dir"
    export RUNNER_TRACKING_ID="" ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="http://0.0.0.0:$PUERTO"
    export DOTNET_gcServer=0
    nohup "./${PROD_BIN:-WorkSpaceManager.BookingService}" >"$PROD/booking.log" 2>&1 </dev/null &
    echo $! >"$PROD/pid" )
  for _ in $(seq "${PROD_ESPERA:-90}"); do
    if check; then echo "OK: $v responde en $URL"; return 0; fi
    if ! vivo; then echo "ERROR: el proceso de $v ha terminado al arrancar"; tail -n 15 "$PROD/booking.log"; return 1; fi
    sleep 1
  done
  echo "ERROR: $v no responde"; tail -n 15 "$PROD/booking.log"; return 1
}

desplegar() {
  local paquete="$1" v="$2" dir="$PROD/releases/$2"
  if [[ "$(actual)" = "$v" ]]; then stop; fi
  rm -rf "${dir:?}"; mkdir -p "$dir"
  tar -xzf "$paquete" -C "$dir"
  if [[ "$(actual)" != "$v" ]]; then actual >"$PROD/anterior"; fi
  echo "$v" >"$PROD/actual"
  start
}

rollback() {
  local v; v="$(anterior)"
  [[ -n "$v" ]] || { echo "No hay versión anterior"; return 1; }
  echo "Rollback: $(actual) -> $v"
  echo "$v" >"$PROD/actual"
  start
}

status() {
  echo "Host: $(hostname) · versión: $(actual) · anterior: $(anterior)"
  if check; then echo "Estado: ACTIVO"; curl -fsS "$URL/version"; echo; else echo "Estado: CAÍDO"; fi
}

case "${1:-}" in
  desplegar) desplegar "$2" "$3" ;;
  rollback|start|stop|status|check) "$1" ;;
  *) echo "Uso: $0 desplegar <tar.gz> <version> | rollback | start | stop | status | check"; exit 2 ;;
esac
