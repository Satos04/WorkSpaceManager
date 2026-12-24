"""Métricas DORA a partir de la API de GitHub (despliegues, PR y tickets).

Uso: GITHUB_TOKEN=... python ops/dora.py usuario/repo [--dias 30] [--csv dora.csv]

- Despliegue: cada 'deployment' del entorno production creado por entrega.yml.
- Lead time: del primer commit de la PR al estado 'success' del despliegue que la contiene.
- CFR: despliegues fallidos, o citados en un ticket 'change-failure' ("Despliegue: <tag>"), sobre el total.
- MTTR: de la apertura al cierre de los tickets 'incident'.
"""
import argparse
import csv
import json
import os
import re
import urllib.parse
import urllib.request
from datetime import datetime, timedelta, timezone
from statistics import mean, median

API = "https://api.github.com"


def get(ruta, **params):
    url = f"{API}{ruta}"
    if params:
        url += "?" + urllib.parse.urlencode(params)
    cab = {"Accept": "application/vnd.github+json", "User-Agent": "dora-script"}
    if os.environ.get("GITHUB_TOKEN"):
        cab["Authorization"] = "Bearer " + os.environ["GITHUB_TOKEN"]
    with urllib.request.urlopen(urllib.request.Request(url, headers=cab), timeout=30) as r:
        return json.load(r)


def paginas(ruta, **params):
    n = 1
    while True:
        lote = get(ruta, per_page=100, page=n, **params)
        yield from lote
        if len(lote) < 100:
            return
        n += 1


def fecha(s):
    return datetime.fromisoformat(s.replace("Z", "+00:00"))


def dur(horas):
    if horas is None:
        return "sin datos"
    if horas < 1:
        return f"{horas * 60:.1f} min"
    return f"{horas:.1f} h" if horas < 48 else f"{horas / 24:.1f} días"


def despliegues(repo, desde):
    res = []
    for d in paginas(f"/repos/{repo}/deployments", environment="production"):
        if fecha(d["created_at"]) < desde:
            continue
        # Un despliegue correcto pasa a 'inactive' cuando llega otro: se mira todo el historial de estados
        estados = {}
        for s in paginas(f"/repos/{repo}/deployments/{d['id']}/statuses"):
            t = fecha(s["created_at"])
            estados[s["state"]] = min(t, estados.get(s["state"], t))
        final = next((e for e in ("success", "failure", "error") if e in estados), None)
        if final:
            res.append({"tag": d["ref"], "sha": d["sha"], "ok": final == "success", "fin": estados[final]})
    return sorted(res, key=lambda d: d["fin"])


def prs_de(repo, sha, base):
    """PR contenidas en un despliegue: las de los commits posteriores al último despliegue correcto."""
    shas = [c["sha"] for c in get(f"/repos/{repo}/compare/{base}...{sha}")["commits"]] if base else [sha]
    prs = {}
    for s in shas:
        for pr in get(f"/repos/{repo}/commits/{s}/pulls"):
            if pr.get("merged_at") and pr["base"]["repo"]["full_name"].lower() == repo.lower():
                prs[pr["number"]] = pr
    return prs


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("repo")
    ap.add_argument("--dias", type=int, default=30)
    ap.add_argument("--csv")
    a = ap.parse_args()
    desde = datetime.now(timezone.utc) - timedelta(days=a.dias)

    deps = despliegues(a.repo, desde)
    tickets = [i for i in paginas(f"/repos/{a.repo}/issues", state="all", labels="incident")
               if "pull_request" not in i and fecha(i["created_at"]) >= desde]
    cambios_malos = set()
    for i in paginas(f"/repos/{a.repo}/issues", state="all", labels="change-failure"):
        cambios_malos.update(re.findall(r"Despliegue:\s*`?([\w./-]+)", i.get("body") or ""))

    filas, leads, base = [], [], None
    for d in deps:
        d["fallo"] = not d["ok"] or d["tag"] in cambios_malos
        propios = []
        if d["ok"]:
            for n in prs_de(a.repo, d["sha"], base):
                primero = min(fecha(c["commit"]["author"]["date"]) for c in paginas(f"/repos/{a.repo}/pulls/{n}/commits"))
                propios.append((n, (d["fin"] - primero).total_seconds() / 3600))
            base = d["sha"]
        leads += [h for _, h in propios]
        filas.append([d["tag"], d["fin"].strftime("%Y-%m-%d %H:%M:%S"), "correcto" if d["ok"] else "fallido",
                      "sí" if d["fallo"] else "no", ", ".join(f"PR {n}: {dur(h)}" for n, h in propios) or "-"])

    rec = [(i, (fecha(i["closed_at"]) - fecha(i["created_at"])).total_seconds() / 3600)
           for i in tickets if i.get("closed_at")]
    ok = sum(d["ok"] for d in deps)
    malos = sum(d["fallo"] for d in deps)
    resumen = [
        ["Frecuencia de despliegue", f"{ok} correctos en {a.dias} días ({ok * 7 / a.dias:.2f}/semana)"],
        ["Lead Time for Changes", f"mediana {dur(median(leads) if leads else None)} ({len(leads)} PR)"],
        ["Change Failure Rate", f"{100 * malos / len(deps):.0f} % ({malos} de {len(deps)})" if deps else "sin datos"],
        ["MTTR", f"media {dur(mean(h for _, h in rec) if rec else None)} ({len(rec)} incidentes, {len(tickets) - len(rec)} abiertos)"],
    ]

    print(f"## Métricas DORA de {a.repo}\n\n| Métrica | Valor |\n|---|---|")
    for f in resumen:
        print("| " + " | ".join(f) + " |")
    print("\n### Despliegues a producción\n\n| Versión | Fin (UTC) | Resultado | Cuenta en CFR | Lead time |\n|---|---|---|---|---|")
    for f in filas:
        print("| " + " | ".join(f) + " |")
    print("\n### Incidentes\n\n| Ticket | Apertura | Cierre | Recuperación |\n|---|---|---|---|")
    horas = {i["number"]: h for i, h in rec}
    for i in tickets:
        print(f"| {i['number']} {i['title']} | {i['created_at']} | {i.get('closed_at') or 'abierto'} | {dur(horas.get(i['number']))} |")

    if a.csv:
        with open(a.csv, "w", newline="", encoding="utf-8") as f:
            w = csv.writer(f)
            w.writerow(["metrica", "valor"])
            w.writerows(resumen)
            w.writerow([])
            w.writerow(["version", "fin_utc", "resultado", "cuenta_en_cfr", "lead_time"])
            w.writerows(filas)


if __name__ == "__main__":
    main()
