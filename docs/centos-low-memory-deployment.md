# CentOS Low-Memory Deployment

This guide deploys Zane Site on a small CentOS server with Docker Compose.
For a 2 GB server, do not build images on the server. Build images on a local
machine or CI, push them to a registry, then let the server pull and run them.
The deployment scripts enable `deploy/docker-compose.2g.yml` by default.

## 1. DNS and Firewall

Point `wangcaixiaoqiang.com` to the server public IP.

Open HTTP and HTTPS:

```bash
sudo firewall-cmd --permanent --add-service=http
sudo firewall-cmd --permanent --add-service=https
sudo firewall-cmd --reload
```

Only ports `80` and `443` should be public. PostgreSQL, API, admin, web,
Meilisearch, and MinIO should stay inside the Docker network.

## 2. Install Docker

```bash
sudo dnf -y install yum-utils git
sudo dnf config-manager --add-repo https://download.docker.com/linux/centos/docker-ce.repo
sudo dnf -y install docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
sudo systemctl enable --now docker
docker compose version
```

## 3. Add Swap for 2 GB Servers

This does not expand paid cloud memory. It adds disk-backed swap so the kernel
has breathing room during short memory spikes. Without swap, a 2 GB server can
freeze or kill Docker processes when PostgreSQL, API, frontend, and Caddy start
together.

```bash
sudo fallocate -l 4G /swapfile
sudo chmod 600 /swapfile
sudo mkswap /swapfile
sudo swapon /swapfile
echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab
echo 'vm.swappiness=10' | sudo tee /etc/sysctl.d/99-zane-site.conf
sudo sysctl --system
free -h
```

If the server previously froze, check for OOM logs:

```bash
sudo journalctl -k -b | grep -i -E "oom|killed process|out of memory"
```

## 4. Prepare Files

```bash
sudo mkdir -p /opt/zane-site
sudo chown "$USER:$USER" /opt/zane-site
cd /opt/zane-site
git clone <your-repository-url> .
```

Create production env:

```bash
cp deploy/.env.production.example deploy/.env.production
vim deploy/.env.production
```

Set strong values for:

- `POSTGRES_PASSWORD`
- `ADMIN_INITIAL_PASSWORD`
- `JWT_SIGNING_KEY`
- `SECURITY_REFRESH_TOKEN_SALT`
- `SECURITY_VERIFICATION_CODE_SALT`
- `SECURITY_DELETED_EMAIL_SALT`
- `MEILI_MASTER_KEY`
- `MINIO_ROOT_PASSWORD`
- SMTP values if email should be sent

Set image names:

```env
API_IMAGE=registry.example.com/zane-site-api:latest
WEB_IMAGE=registry.example.com/zane-site-web:latest
ADMIN_IMAGE=registry.example.com/zane-site-admin:latest
```

## 5. Build Images Off the Server

Run this on your local machine or CI, not on the 2 GB server:

```bash
cp deploy/.env.production.example deploy/.env.production
vim deploy/.env.production
PUSH_IMAGES=yes sh deploy/scripts/build-images.sh
```

The server deployment expects these images to be available in your registry.

## 6. Deploy on the Server

Run preflight first:

```bash
cd /opt/zane-site
sh deploy/scripts/preflight.sh
```

It checks Docker, Compose config, required secrets, weak example values, and
prints memory/swap information.

```bash
cd /opt/zane-site
sh deploy/scripts/deploy.sh
```

By default this uses:

- `deploy/docker-compose.prod.yml`
- `deploy/docker-compose.2g.yml`

The production compose file starts only:

- `api`
- `web`
- `admin`
- `postgres`
- `caddy`

`meilisearch` and `minio` are behind the `extras` profile and are not started
by default.

To start optional services later:

```bash
cd /opt/zane-site/deploy
docker compose -f docker-compose.prod.yml --env-file .env.production --profile extras up -d
```

On a 2 GB server, avoid the optional `extras` profile unless traffic is very
low and swap is enabled.

## 7. Verify

```bash
sh deploy/scripts/healthcheck.sh
```

Expected API response:

```json
{"status":"healthy"}
```

Open:

- `https://wangcaixiaoqiang.com/home`
- `https://wangcaixiaoqiang.com/admin`
- `https://wangcaixiaoqiang.com/api/health`

After first admin login, change the initial password from the backend.

To inspect memory, containers, and recent OOM logs:

```bash
sh deploy/scripts/status.sh
```

## 8. Update

```bash
cd /opt/zane-site
git pull
sh deploy/scripts/deploy.sh
```

If code changed and images need rebuilding, build and push images off-server
first, then deploy.

## 9. Backup

```bash
cd /opt/zane-site
sh deploy/scripts/backup.sh
```

Backups are written to `deploy/backups`:

- `postgres-YYYYMMDD-HHMMSS.sql.gz`
- `media-YYYYMMDD-HHMMSS.tar.gz`

Copy backups off the server regularly.

## 10. Restore

Restore is destructive and requires explicit confirmation:

```bash
cd /opt/zane-site
CONFIRM_RESTORE=yes sh deploy/scripts/restore.sh \
  deploy/backups/postgres-YYYYMMDD-HHMMSS.sql.gz \
  deploy/backups/media-YYYYMMDD-HHMMSS.tar.gz
```

To restore only database:

```bash
CONFIRM_RESTORE=yes sh deploy/scripts/restore.sh deploy/backups/postgres-YYYYMMDD-HHMMSS.sql.gz
```

## 11. Low-Memory Notes

Do not run this on a 2 GB server:

```bash
docker compose up -d --build
```

That can run Node, Nuxt, Vite, and .NET publish at the same time and may trigger
OOM. Use prebuilt images and `deploy/scripts/deploy.sh`.

The 2 GB override applies approximate limits:

- API: 512 MB
- Frontend SSR: 384 MB
- Admin static site: 128 MB
- PostgreSQL: 512 MB
- Caddy: 96 MB

Leave the server with spare memory for the kernel, Docker, SSH, and short
traffic spikes. If the site still freezes, stop optional services first and
check:

```bash
sh deploy/scripts/status.sh
```

To disable the 2 GB override on a larger server:

```bash
LOW_MEMORY_MODE=no sh deploy/scripts/deploy.sh
```

Recommended memory:

- 2 GB: only for the reduced runtime with swap.
- 4 GB: acceptable for light traffic.
- 8 GB: recommended for more comfortable operation.
