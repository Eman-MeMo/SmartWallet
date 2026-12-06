# SmartWallet frontend — foundation

Requires Node 20.19+ and npm. Start the backend with its HTTPS launch profile on https://localhost:7260, then run `npm ci` and `npm start`. The Angular development server proxies `/api` to the backend. This development-only proxy uses `secure: false` because Node on this machine rejects the locally trusted ASP.NET self-signed development certificate. It disables upstream certificate verification only for this proxy; do not use this setting in production. Production requires a valid trusted certificate and compatible same-origin or same-site deployment.

Alternatively, export the **public certificate only** in PEM format, configure Node to trust it, and set `secure: true` in the development proxy. For example, run `dotnet dev-certs https --check` to identify the certificate thumbprint, then in PowerShell:

```powershell
$devCertificate = Get-Item 'Cert:\CurrentUser\My\<thumbprint>'
$publicCertPath = Join-Path $env:LOCALAPPDATA 'smartwallet-localhost-public.pem'
[System.IO.File]::WriteAllText($publicCertPath, $devCertificate.ExportCertificatePem())
$env:NODE_EXTRA_CA_CERTS = $publicCertPath
npm start
```

Replace `<thumbprint>` with the verified development certificate thumbprint, and set `secure: true` before starting the server. `NODE_EXTRA_CA_CERTS` is read at Node process startup. Never export or share the private key for this purpose. Re-export the public certificate after certificate rotation. The extra trust applies to Node processes started with this environment variable, not just the proxy.

Run `npm run build` and `npm test -- --watch=false --browsers=ChromeHeadless`. CSRF tokens are held in memory. After a future login or identity change, clear and reacquire the token before protected requests.

Registration is available at `/register`; email confirmation and resend are available at `/verify-email`. Email delivery requires working backend SMTP settings. The resend endpoint intentionally returns a generic message, so its response does not confirm delivery. Sign-in is available at `/login` and a protected session page at `/account`. Signing out revokes all sessions for the account. The backend access cookie expires after 15 minutes and there is no refresh token. Deposit, withdrawal, and transfer are available at `/wallet/deposit`, `/wallet/withdraw`, and `/wallet/transfer`; the backend must include the `X-Expected-User-Id` account consistency check. Restart the API after rebuilding it. Unconfirmed operations are stored in sessionStorage, scoped to the user and operation type, with the original key and payload. Recovery is limited to the same browser tab; closing the tab or clearing site data can remove the recovery record. Do not enter authentication secrets into operation descriptions.
