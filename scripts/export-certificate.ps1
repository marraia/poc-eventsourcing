<#
.SYNOPSIS
  Exporta para ./certs a cadeia de certificados que esta máquina recebe ao acessar o NuGet e o npm.

.DESCRIPTION
  Em redes com inspeção de HTTPS, quem assina a conexão é o proxy/antivírus, não o site.
  O Windows confia nesse certificado, mas os containers Linux do build não, e o restore falha com UntrustedRoot.
  Este script captura essa cadeia (intermediários e raiz) e salva em PEM (.crt) para o Docker instalar no build.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\export-certificate.ps1
#>
param(
    [string[]] $Hosts = @('api.nuget.org', 'registry.npmjs.org'),
    [string] $OutDir = (Join-Path $PSScriptRoot '..\certs')
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path

function Get-CertificateChain([string] $HostName) {
    $tcp = New-Object System.Net.Sockets.TcpClient($HostName, 443)
    try {
        $ssl = New-Object System.Net.Security.SslStream($tcp.GetStream(), $false)
        $ssl.AuthenticateAsClient($HostName)
        $leaf = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($ssl.RemoteCertificate)
        $chain = New-Object System.Security.Cryptography.X509Certificates.X509Chain
        [void] $chain.Build($leaf)
        # Índice 0 é o certificado do próprio site; interessam os emissores (intermediários e raiz).
        return @($chain.ChainElements | Select-Object -Skip 1 | ForEach-Object { $_.Certificate })
    }
    finally {
        $tcp.Dispose()
    }
}

function Get-CommonName([System.Security.Cryptography.X509Certificates.X509Certificate2] $Cert) {
    $name = $Cert.GetNameInfo([System.Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false)
    if (-not $name) { $name = $Cert.Subject }
    return $name
}

$exported = @{}
foreach ($hostName in $Hosts) {
    Write-Host "Conectando em $hostName..." -ForegroundColor Cyan
    try {
        $issuers = Get-CertificateChain $hostName
    }
    catch {
        Write-Warning "Não foi possível conectar em ${hostName}: $($_.Exception.Message)"
        continue
    }

    foreach ($cert in $issuers) {
        $commonName = Get-CommonName $cert
        Write-Host "  emissor: $commonName"
        if ($exported.ContainsKey($cert.Thumbprint)) { continue }

        $safeName = ($commonName -replace '[^A-Za-z0-9]+', '-').Trim('-').ToLowerInvariant()
        $file = Join-Path $OutDir ("{0}-{1}.crt" -f $safeName, $cert.Thumbprint.Substring(0, 8).ToLowerInvariant())
        $base64 = [Convert]::ToBase64String($cert.RawData) -replace '(.{64})', "`$1`n"
        $pem = "-----BEGIN CERTIFICATE-----`n$($base64.TrimEnd("`n"))`n-----END CERTIFICATE-----`n"
        [System.IO.File]::WriteAllText($file, $pem, (New-Object System.Text.UTF8Encoding($false)))
        $exported[$cert.Thumbprint] = $file
    }
}

if ($exported.Count -eq 0) {
    Write-Warning 'Nenhum certificado exportado.'
    exit 1
}

Write-Host ''
Write-Host "Certificados salvos em ${OutDir}:" -ForegroundColor Green
$exported.Values | ForEach-Object { Write-Host "  $(Split-Path $_ -Leaf)" }
Write-Host ''
Write-Host 'Se aparecer o nome de um proxy/antivírus (Zscaler, Fortinet, Kaspersky, Avast...), era ele que interceptava.'
Write-Host 'Agora rode:  docker compose build --no-cache ; docker compose up -d'
