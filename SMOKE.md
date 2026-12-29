# LightBilling isolated smoke test

This runs the legacy .NET Core 2.2 API and React frontend. Use test data only.
The API has no login check. Do not expose the web port publicly.
NetworkUtils is excluded. No router or production DB credentials are needed.

Clone https://github.com/allmylovingtoyou/FELightBilling into ../FELightBilling
next to this worktree. The tested frontend revision is afbcfe8.
Name this backend directory LightBilling-docker (the web Dockerfile path
is relative to the frontend build context).

From this directory on a Linux Docker host with Compose v2 or newer:

    (umask 077; test -f .env || echo POSTGRES_PASSWORD=$(openssl rand -hex 24) > .env)
    docker compose build
    docker compose up -d --no-build
    docker compose ps -a
    docker compose logs migrate api
    curl -fsS http://127.0.0.1:18080/
    curl -fsS -H 'Content-Type: application/json' -d '{"skip":0,"limit":10}' http://127.0.0.1:18080/api/House/House

The migrate job applies pending EF migrations to the dedicated Compose
database, then exits with code 0. The API starts only after it succeeds.
PostgreSQL and the API do not publish host ports. To view the UI remotely,
run this from your workstation and open http://127.0.0.1:18080/:

    ssh -N -L 127.0.0.1:18080:127.0.0.1:18080 user@server

Stop with docker compose down. The named database volume is retained.
Keep the same .env if reusing the volume.

## Docker Desktop on Windows

Run .\Start-Local.ps1 from this directory. The script expects the desktop-linux
context. It loads the verified local image archive from the parent directory
if available, otherwise builds from source. It creates a local .env on first
use and opens the browser after the API responds. No backup is imported.
