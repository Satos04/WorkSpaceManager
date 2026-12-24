"""Compara dependencias y vulnerabilidades .NET (también transitivas) entre la rama base y el cambio.

Uso: python ops/deps_diff.py sbom_base.json sbom_nuevo.json vuln_base.json vuln_nuevo.json
Termina con error solo si el cambio INTRODUCE vulnerabilidades altas o críticas.
"""
import json
import sys


def cargar(ruta):
    with open(ruta, encoding="utf-8-sig") as f:
        return json.load(f)


def componentes(sbom):
    return {(c["name"], c.get("version", "")) for c in sbom.get("components", [])}


def vulnerabilidades(informe):
    vistas = set()
    for proyecto in informe.get("projects", []):
        for fw in proyecto.get("frameworks", []):
            for p in fw.get("topLevelPackages", []) + fw.get("transitivePackages", []):
                for v in p.get("vulnerabilities", []):
                    vistas.add((p["id"], p["resolvedVersion"], v["severity"], v["advisoryurl"]))
    return vistas


def main():
    sb, sn, vb, vn = (cargar(r) for r in sys.argv[1:5])
    if "projects" not in vb or "projects" not in vn:
        sys.exit("El informe de vulnerabilidades no tiene proyectos: no se puede evaluar")
    base, nuevo = componentes(sb), componentes(sn)
    print(f"## Cambios en el SBOM\n\n{len(base)} componentes antes, {len(nuevo)} después\n")
    print("| Cambio | Componente | Versión |\n|---|---|---|")
    for signo, grupo in (("añadido", nuevo - base), ("eliminado", base - nuevo)):
        for n, v in sorted(grupo):
            print(f"| {signo} | {n} | {v} |")

    antes, ahora = vulnerabilidades(vb), vulnerabilidades(vn)
    nuevas = ahora - antes
    print(f"\n## Vulnerabilidades\n\nHeredadas: {len(antes & ahora)} · Corregidas: {len(antes - ahora)} · Nuevas: {len(nuevas)}\n")
    for p, v, s, url in sorted(nuevas):
        print(f"- **{s}** {p} {v}: {url}")
    if any(s.lower() in ("high", "critical") for _, _, s, _ in nuevas):
        print("\n**Bloqueado:** el cambio introduce vulnerabilidades altas o críticas.")
        sys.exit(1)


if __name__ == "__main__":
    main()
