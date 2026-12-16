# Olympus sync service on AWS: what is built and how to look after it

The hosting for the pilot (D339; replaces the Azure choice of D334, whose quotas allowed no suitable VM on a new
subscription). Built on 13 Dec 2026 from the AWS CLI, in the practice's AWS project (new AWS experience, region
**us-east-2**, Ohio). `azure.md` stays as the alternative.

This repository is public, so the real identifiers are not written here: `<instance-id>`, `<server-ip>`,
`<security-group>`, `<backup-bucket>` and `<instance-role>` stand for them. Find them in the AWS console (EC2 › Instances,
S3 › Buckets, IAM › Roles) or in `deploy/aws.local.md` on the practice's PC, which git ignores. Never commit them.

## What exists

| Item | Name / value | Notes |
|---|---|---|
| VM | EC2 `olympus-sync` (`<instance-id>`), t3.small (2 vCPU, 2 GB + 2 GB swap), Ubuntu 24.04 | IMDSv2 only, hop limit 2 (the containers reach the role's credentials) |
| Disk | gp3 64 GB, **encrypted** (EBS default key), kept if the VM is terminated | |
| Address | Elastic IP `<server-ip>` | |
| DNS | `sync.olympusmedicalphysics.com` A `<server-ip>`, Cloudflare, **DNS only** (not proxied) | Caddy gets its certificate directly |
| Firewall | security group `<security-group>`: 80 and 443 (TCP, and UDP 443) from anywhere; **no SSH port** | |
| Backups | S3 `<backup-bucket>`: public access blocked, SSE-S3, TLS-only policy, versioning | lifecycle: `olympus-sync/access-log/` 2,190 days (6 years); old versions under `olympus-sync/rows/` 30 days; unfinished uploads 7 days |
| Credentials | IAM role and instance profile `<instance-role>`: `AmazonSSMManagedInstanceCore` plus `backups-bucket` (list, get, put under `olympus-sync/`, delete only under `olympus-sync/rows/`) | **no access keys exist**: Litestream and rclone take the role's short-lived credentials (`AWS_ACCESS_KEY_ID` stays empty in `.env`) |
| Service | `/opt/olympus` (a clone of this repository), `/opt/olympus/deploy/.env` (`chmod 600`) | `BACKUP_KIND=s3`, `AWS_REGION=us-east-2` |

Cost: about $22 a month (t3.small ~$15, disk ~$5, address ~$4, S3 cents); the project's $100 Free-plan credit covers the
pilot.

## Getting a shell on the VM (no SSH)

AWS console › EC2 › Instances › `olympus-sync` › **Connect** › **Session Manager** › Connect. You get a browser shell
as `ssm-user`; use `sudo` for Docker. Every session is logged by Systems Manager. From a computer with the AWS CLI and
the Session Manager plugin: `aws ssm start-session --target <instance-id> --profile olympus --region us-east-2`.

Then the runbook (`README.md`) applies with `cd /opt/olympus/deploy` in place of `~/olympus/deploy`.

### One command without a browser (from the practice's PC)

Since 2026-12-15 AWS refuses **Run Command** on this VM: `aws ssm send-command` is accepted, then ends with `AccessDenied`.
The cause is not known; restarting `amazon-ssm-agent` did not help. Session Manager works, so use it instead. It needs the
plugin: `winget install --id Amazon.SessionManagerPlugin --exact`, then a new PowerShell window. A read-only check (Windows
PowerShell):

```powershell
$json = Join-Path $env:TEMP 'olympus-session.json'
@'
{"command":["sh -c \"cd /opt/olympus && sudo git fetch --dry-run && sudo docker ps; echo result=$?\""]}
'@ | Set-Content $json -Encoding ascii
aws ssm start-session --target <instance-id> --profile olympus --region us-east-2 --document-name AWS-StartNonInteractiveCommand --parameters "file://$json"
Remove-Item $json
```

- Keep the `sh -c`: AWS starts one program, not a shell.
- Read `result=`, not the exit code of `aws`: that is 0 even when the command on the VM failed.

## The set-up secret

`SYNC_SETUP_SECRET` was made on the VM and is only in `.env`. To read it (once, for *Set Up Server* in the app):
`sudo grep ^SYNC_SETUP_SECRET /opt/olympus/deploy/.env`. Afterwards empty it and restart:
`sudo sed -i 's/^SYNC_SETUP_SECRET=.*/SYNC_SETUP_SECRET=/' /opt/olympus/deploy/.env && cd /opt/olympus/deploy && sudo docker compose up -d sync`.

## Updating the service

```bash
cd /opt/olympus && sudo git pull && cd deploy && sudo docker compose up -d --build
```

From the practice's PC, put this in the JSON of *One command without a browser* (above). It runs the update as a job on the VM,
so a lost session does not stop the build. First used on 2026-12-15 (2.91.0): about 4 minutes, with a short break at the
end. Before it, keep the running build for rollback: `sudo docker tag olympus-sync:latest olympus-sync:rollback-<date>`. To go
back: `sudo docker tag olympus-sync:rollback-<date> olympus-sync:latest`, then `sudo docker compose up -d --no-build` in
`/opt/olympus/deploy`.

```json
{"command":["sudo systemd-run --unit=olympus-redeploy --collect /bin/sh -c \"cd /opt/olympus && git pull --ff-only && cd deploy && docker compose up -d --build; echo result=$?\""]}
```

Follow it with `sudo journalctl -u olympus-redeploy -n 30 --no-pager` in the same way until it shows `result=0`, then check
`/health` and `/app/`.

The image also builds the browser client and the service serves it at `https://sync.olympusmedicalphysics.com/app/`, on the API's own origin, so it needs no `Sync__BrowserOrigins` and no other new setting. The first build after this change takes a few minutes more (the WebAssembly publish).

## Website

The marketing site is a static site on S3. It does not use the sync VM. Files: `website/` in this repository.

| Item | Name / value | Notes |
|---|---|---|
| Site bucket | `olympusmedicalphysics.com`, us-east-2, website hosting, index document `index.html` | public read of its objects only (bucket policy; ACLs stay blocked): put nothing private in it |
| Redirect bucket | `www.olympusmedicalphysics.com`, us-east-2 | empty; redirects every request to `https://olympusmedicalphysics.com` |

**To update it:** change `website/index.html`, then run
`powershell -NoProfile -ExecutionPolicy Bypass -File website/deploy.ps1`. Browsers see the change within about 5 minutes.
The download buttons point at `Olympus-win-Setup.exe` and `Olympus-osx-Setup.pkg` on the update feed, which each release
replaces, so a release needs no change to the site.

**To remake the screenshots** after the app's look changes: run `website/make-images.ps1`, look at each file in `website/img/`,
then run `website/deploy.ps1`. The script takes them from the app on demonstration data (made-up sites). Never put a screenshot of
a real database on the site.

**DNS (Cloudflare), both proxied** (S3 finds the bucket by host name, so the bucket names must equal the host names):

| Type | Name | Target |
|---|---|---|
| CNAME | `@` | `olympusmedicalphysics.com.s3-website.us-east-2.amazonaws.com` |
| CNAME | `www` | `www.olympusmedicalphysics.com.s3-website.us-east-2.amazonaws.com` |

An S3 website endpoint speaks HTTP only, so these two host names need the SSL/TLS mode **Flexible**. If the zone is on
Full or Full (strict), set it with a Configuration Rule for the two host names; leave the zone mode alone. The `sync`
record stays **DNS only**.

## Before real patient data (not needed for the pilot)

1. AWS Settings › upgrade the project from the Free plan to the paid plan.
2. AWS Artifact › Agreements › accept the **AWS Business Associate Addendum** for the account. Keep a copy for HIPAA
   checklist row 1. EC2, EBS, S3 and Systems Manager are HIPAA-eligible services.
3. Tick the HIPAA checklist rows with this page as evidence.

## Stopping it

Terminate the VM, release the address, delete the bucket (only once its data is safe elsewhere), the role and the
security group. Stopping only the VM keeps the disk and the address (~$9 a month).
