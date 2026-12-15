# Security

## Dashboard defaults

Only the host PC can open the dashboard by default. Keep it on a trusted LAN or VPN. Don't forward its port to the internet.

The public health check returns basic status. Detailed diagnostics use the admin route.

## Admin token

The server creates `config/tsc-admin-token.txt` if it's missing. Use `TSC_ADMIN_TOKEN` to supply the token through the environment. The older variable still works for existing installs.

If you enable remote access, require the token for all changes, including saving, resetting and reloading settings.

## Payments

The server checks which service you selected and reads the price from its own settings. It ignores prices sent by the client. You get a credit only after payment succeeds.

## Reporting issues

Please report security issues to me privately before sharing details in public.
