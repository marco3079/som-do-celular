#!/usr/bin/env python3
"""Gera o .ipa da App Store com a extensão de transmissão assinada.

Roda dentro do contêiner do xtool-docker, na pasta apps/ do projeto:
    python3 ios/gerar_ipa.py --conta <id> --versao 1.0.0 --build 1
    python3 ios/gerar_ipa.py --teste        # certificado descartável, sem falar com a Apple

O painel assina só o app principal; aqui a extensão também recebe o próprio perfil.
Depois, envie o .ipa pelo painel (Publicar > App Store > arquivo pronto).
"""
import argparse, glob, os, plistlib, shutil, subprocess, sys

APP = "com.marco3079.somdocelular"
EXT = APP + ".transmissao"
PAINEL = "/opt/panel"
RAIZ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def rodar(*cmd, **kw):
    print("$", " ".join(c if len(c) < 90 else c[:87] + "..." for c in cmd), flush=True)
    subprocess.run(cmd, check=True, **kw)


def garantir_bundle_id(asc, ident, nome):
    achados = [b for b in asc.all("/v1/bundleIds", **{"filter[identifier]": ident})
               if b["attributes"]["identifier"] == ident]
    if not achados:
        print("Registrando", ident)
        asc.req("POST", "/v1/bundleIds", {"data": {"type": "bundleIds", "attributes": {
            "identifier": ident, "name": nome, "platform": "IOS"}}})


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--conta")
    p.add_argument("--versao", default="1.0.0")
    p.add_argument("--build", default="1")
    p.add_argument("--teste", action="store_true")
    a = p.parse_args()
    if not a.teste and not a.conta:
        p.error("informe --conta ou --teste")

    sys.path.insert(0, PAINEL)
    import release
    work = os.path.join(RAIZ, "xtool", "release")
    rodar("xtool", "dev", "build", "-c", "release", cwd=RAIZ)
    shutil.rmtree(work, ignore_errors=True)
    app = os.path.join(work, "Payload", "SomDoCelular.app")
    shutil.copytree(os.path.join(RAIZ, "xtool", "SomDoCelular.app"), app, symlinks=True)
    ext = os.path.join(app, "PlugIns", "Transmissao.appex")

    # Versão e chaves do Xcode iguais nos dois: a App Store recusa se forem diferentes.
    for pasta in (app, ext):
        arq = os.path.join(pasta, "Info.plist")
        with open(arq, "rb") as f:
            info = plistlib.load(f)
        info.update(release.dt_keys())
        info.update(CFBundleShortVersionString=a.versao, CFBundleVersion=a.build)
        if pasta == app:
            release.compile_icons(RAIZ, release.read_yaml_bundle(RAIZ), app, info, work)
        with open(arq, "wb") as f:
            plistlib.dump(info, f, fmt=plistlib.FMT_BINARY)

    if a.teste:
        cert = os.path.join(work, "teste.pem")
        rodar("rcodesign", "generate-self-signed-certificate", "--person-name", "Teste", "--pem-unified-filename", cert,
              stdout=subprocess.DEVNULL)
        pems, perfis, time = [cert], {}, "TESTE12345"
    else:
        import store
        from asc import ASC
        k = store.asc_key(a.conta)
        asc = ASC(k.get("issuerId"), k.get("keyId"), k.get("p8"))
        garantir_bundle_id(asc, APP, "Som do Celular")
        garantir_bundle_id(asc, EXT, "Som do Celular Transmissao")
        cert_id, chave, cert = asc.ensure_distribution_cert(store.signing_dir(a.conta))
        pems = [cert, chave]
        perfis = {app: asc.app_store_profile(APP, cert_id), ext: asc.app_store_profile(EXT, cert_id)}

    escopos = []
    for pasta, ident, escopo in ((app, APP, ""), (ext, EXT, "PlugIns/Transmissao.appex:")):
        if perfis:
            with open(os.path.join(pasta, "embedded.mobileprovision"), "wb") as f:
                f.write(perfis[pasta])
            ent, time = release.entitlements_from_profile(perfis[pasta], RAIZ, {})
        else:
            ent = {"application-identifier": f"{time}.{ident}", "get-task-allow": False}
        # Primeiro grupo igual nos dois: é por ele que o app passa o endereço do PC à extensão.
        ent["keychain-access-groups"] = [f"{time}.{APP}"]
        arq = os.path.join(work, ident + ".plist")
        with open(arq, "wb") as f:
            plistlib.dump(ent, f)
        escopos += ["--entitlements-xml-file", escopo + arq]

    rodar("rcodesign", "sign", *[x for c in pems for x in ("--pem-file", c)], *escopos, app)
    nome = f"SomDoCelular-{a.versao}-{a.build}{'-teste' if a.teste else ''}.ipa"
    ipa = os.path.join(RAIZ, "xtool", nome)
    if os.path.exists(ipa):
        os.remove(ipa)
    rodar("zip", "-qry", ipa, "Payload", cwd=work)
    print("IPA pronto:", ipa)


if __name__ == "__main__":
    main()
