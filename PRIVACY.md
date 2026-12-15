# Privacy

TSC's default setup has no telemetry, analytics, automatic downloads or external service calls.

## What the server reads

- Your settings in `config/tsc-config.json` and the admin token in `config/tsc-admin-token.txt`.
- Your profile and stash through SPT when you pay for support or check what you've bought.
- Purchase records in TSC's server storage.

## What the server saves

The server saves settings and purchase records. It creates an admin token if you don't have one. When you buy support, the server deducts the payment from your stash and updates your profile.

Upgrades can copy data from files with older names. New installs use TSC filenames.

## Dashboard

By default, only the host PC can open the dashboard. Keep it off the public internet. For remote access, use a trusted LAN or VPN and require the admin token for changes. See [Security](SECURITY.md).
