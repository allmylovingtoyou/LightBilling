#!/bin/bash
set -euo pipefail
docker run --rm --network bridge -v /etc/letsencrypt:/etc/letsencrypt -v /var/www/lb-acme:/var/www/lb-acme -v /var/log/letsencrypt:/var/log/letsencrypt certbot/certbot@sha256:413b8d8eecba42541b89c2e0fa9bcc858ac110447371a7f4fd79b789283344dc renew --no-random-sleep-on-renew --cert-name PUBLIC_IPV4 --quiet "$@"
nginx -t
systemctl reload nginx
