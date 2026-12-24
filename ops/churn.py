"""Code churn por fichero: (líneas añadidas + borradas) / líneas actuales.

Uso: python ops/churn.py [rango de git, p. ej. origin/master..HEAD] [--desde "90 days ago"]
"""
import argparse
import re
import subprocess
from collections import defaultdict
from pathlib import Path

EXT = {".cs", ".ts", ".tsx", ".js", ".csproj", ".yml", ".py", ".sh"}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("rango", nargs="?", default="HEAD")
    ap.add_argument("--desde")
    ap.add_argument("--top", type=int, default=10)
    a = ap.parse_args()
    if not re.fullmatch(r"[\w/][\w./~^-]*", a.rango):
        ap.error("rango de git no válido")

    cmd = ["git", "-c", "core.quotepath=off", "log", "--no-merges", "--no-renames", "--numstat", "--format=@%h"]
    if a.desde:
        cmd.append(f"--since={a.desde}")
    salida = subprocess.run(cmd + [a.rango, "--"], capture_output=True, text=True, encoding="utf-8", check=True).stdout

    datos = defaultdict(lambda: [0, 0, 0])  # añadidas, borradas, commits
    commits = 0
    for linea in salida.splitlines():
        if linea.startswith("@"):
            commits += 1
            continue
        partes = linea.split("\t")
        if len(partes) == 3 and partes[0] != "-" and Path(partes[2]).suffix in EXT:
            d = datos[partes[2]]
            d[0] += int(partes[0])
            d[1] += int(partes[1])
            d[2] += 1

    mas, menos = sum(d[0] for d in datos.values()), sum(d[1] for d in datos.values())
    print(f"## Code churn (`{a.rango}`{', desde ' + a.desde if a.desde else ''})\n")
    print(f"{commits} commits, {len(datos)} ficheros de código, +{mas} / -{menos} líneas\n")
    print("| Fichero | Commits | + | - | Churn |\n|---|---|---|---|---|")
    for f, (m, b, c) in sorted(datos.items(), key=lambda x: -(x[1][0] + x[1][1]))[: a.top]:
        p = Path(f)
        loc = len(p.read_text(encoding="utf-8", errors="ignore").splitlines()) if p.exists() else 0
        ratio = f"{100 * (m + b) / loc:.0f} %" if loc else "borrado"
        print(f"| {f} | {c} | {m} | {b} | {ratio} |")


if __name__ == "__main__":
    main()
