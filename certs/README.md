# Certificados extras (redes com inspeção de HTTPS)

Coloque aqui certificados raiz/intermediários em formato **PEM** com extensão **`.crt`**.
Eles são instalados nas imagens de build da API (para o `dotnet restore`) e do frontend (para o `npm ci`).

Use quando o `docker compose up --build` falhar com:

```
error NU1301: Unable to load the service index for source https://api.nuget.org/v3/index.json
The remote certificate is invalid ... UntrustedRoot
```

Isso acontece quando a rede ou o antivírus inspeciona o HTTPS (Zscaler, Netskope, Fortinet, proxy corporativo,
Kaspersky, Avast, ESET...). O Windows confia no certificado deles, mas o container Linux não.

## Como gerar (Windows)

Na raiz do repositório:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\export-certificate.ps1
docker compose build --no-cache
docker compose up -d
```

O script conecta em `api.nuget.org` e `registry.npmjs.org` **pela sua rede** e exporta a cadeia de
certificados que a máquina recebeu, ou seja, exatamente o certificado que está interceptando.

## Manualmente

Peça o certificado raiz à equipe de TI (ou exporte em `certmgr.msc` → *Autoridades de Certificação Raiz
Confiáveis* → botão direito → *Todas as tarefas → Exportar* → **X.509 codificado em Base-64 (.cer)**)
e salve aqui com a extensão `.crt`.

> Os arquivos `.crt`/`.pem` desta pasta são ignorados pelo git: cada máquina usa os seus.
