# Olympus sync service on Azure: the steps you do by hand

The hosting choice for the pilot and the rollout: **one small Azure Linux VM in a US region, under Microsoft's HIPAA
BAA**, with the backups in an Azure Storage account in the same region. About $25–40 a month (B2s_v2 VM ~$30-35, its disk
~$5, storage a few dollars). This page turns `README.md` *Before you start* into exact Azure steps. After the last step,
go on with `README.md` *First deployment* and then `pilot.md`.

Everything below runs in **Azure Cloud Shell (Bash)**: portal.azure.com, the `>_` button at the top. Nothing needs to be
installed on your own computer. Time: about 45 minutes, plus up to a day for DNS.

## 1. The account and the BAA (portal, about 10 minutes)

1. Make an Azure account at azure.microsoft.com with a **pay-as-you-go** subscription (Microsoft Customer Agreement).
   Use an email address of the practice, not a personal one.
2. **The BAA.** Microsoft does not send a separate BAA to sign. It is part of the Microsoft Product Terms through the
   *Microsoft Products and Services Data Protection Addendum*, which your subscription agreement includes. Azure
   Virtual Machines and Azure Storage are in scope. Keep evidence for the HIPAA checklist (row 1):
   - Download the *HIPAA Business Associate Agreement* and the *Data Protection Addendum* from the Service Trust Portal
     (servicetrust.microsoft.com, sign in with the same account), and save them with the practice's compliance records.
   - Write down the subscription id (`az account show --query id -o tsv`) and the date.
3. Turn on **multi-factor authentication** for this account (Microsoft Entra ID › Users › your account, or the
   security defaults). This account can read every backup.
4. Set a **budget alert**: Cost Management › Budgets › Add, $50 a month, an email at 80 %.

## 2. Names used below

Open Cloud Shell (Bash) and paste this once. Change the three marked values. Keep the window open for steps 3–6: the
later commands use these variables.

```bash
RG=olympus-sync                       # resource group
LOC=westus3                           # US region (West US 3, Arizona; West US 2 had no x64 B-series machines free in Dec 2026)
VM=olympus-sync-vm
SA=olympussync$RANDOM                 # storage account: 3-24 lower-case letters and digits, unique in Azure
CONTAINER=olympus-sync-backups
DOMAIN=sync.yourpractice.com          # CHANGE: the DNS name the computers will use
MYIP=YOUR.IP.HERE                     # CHANGE: open https://api.ipify.org on your own computer, not in Cloud Shell (which shows Azure's address)
ADMIN=olympus                         # the Linux user on the VM
echo "$SA" > ~/olympus-storage-account.txt   # Cloud Shell keeps your home folder; you need this name later
```

## 3. Encryption at host and the resource group (about 5 minutes)

Encryption at host encrypts the VM's temporary disk and disk caches too, not only the managed disks (which Azure
always encrypts at rest). It must be registered once per subscription.

```bash
az feature register --namespace Microsoft.Compute --name EncryptionAtHost
# Wait until this prints "Registered" (a few minutes; run it again until it does):
az feature show --namespace Microsoft.Compute --name EncryptionAtHost --query properties.state -o tsv
az provider register --namespace Microsoft.Compute

az group create --name $RG --location $LOC
```

## 4. The VM (about 10 minutes)

```bash
az vm create \
  --resource-group $RG --name $VM --location $LOC \
  --image Ubuntu2404 --size Standard_B2s_v2 \
  --admin-username $ADMIN --generate-ssh-keys \
  --os-disk-size-gb 64 --storage-sku StandardSSD_LRS \
  --encryption-at-host true \
  --public-ip-sku Standard --public-ip-address-allocation static \
  --nsg-rule NONE

# Firewall: 80 and 443 for everyone (Caddy), 22 only from your address. Nothing else.
NSG=$(az network nsg list -g $RG --query "[0].name" -o tsv)
az network nsg rule create -g $RG --nsg-name $NSG -n https --priority 100 --protocol '*' \
  --destination-port-ranges 443 --access Allow --direction Inbound
az network nsg rule create -g $RG --nsg-name $NSG -n http --priority 110 --protocol Tcp \
  --destination-port-ranges 80 --access Allow --direction Inbound
az network nsg rule create -g $RG --nsg-name $NSG -n ssh-from-me --priority 120 --protocol Tcp \
  --source-address-prefixes $MYIP --destination-port-ranges 22 --access Allow --direction Inbound

# Operating system security updates, installed by Azure in a maintenance window
az vm update -g $RG -n $VM --set osProfile.linuxConfiguration.patchSettings.patchMode=AutomaticByPlatform

# The address for DNS (step 6) and for SSH
az vm show -d -g $RG -n $VM --query publicIps -o tsv
```

- **Quota first (new accounts):** a new subscription allows 0 vCPUs of the B-series v2 family, and `az vm create` then
  fails (sometimes with a crash of the CLI itself). Before step 4: portal › Quotas › Compute › Region West US 3 ›
  *Standard Bsv2 Family vCPUs* › request 2. Check with `az vm list-usage -l westus3 -o table`.
- **Disk size:** 64 GB is enough when the practice's `Assets` folder is under 20 GB. The rule: twice `Assets` plus
  20 GB. A larger disk: change `--os-disk-size-gb` before you create the VM.
- **The SSH key** is in Cloud Shell's `~/.ssh/id_rsa`. Copy `~/.ssh/id_rsa` to the computer you use for SSH (Cloud Shell
  › Manage files › Download). Cloud Shell itself cannot SSH in: the firewall lets in only your own address.
- **Your address changes** (another network): run the `ssh-from-me` rule again with `--source-address-prefixes
  <new address>`; it replaces the old one.
- **No VM backup is needed.** Everything the service keeps goes to the storage account (step 5); a lost VM is rebuilt by
  `README.md` *Disaster recovery*.

## 5. The storage account for backups (about 5 minutes)

Private, HTTPS only, TLS 1.2 or later, encrypted at rest (always on in Azure), versioning and soft delete on.

```bash
az storage account create -g $RG -n $SA -l $LOC \
  --sku Standard_LRS --kind StorageV2 --access-tier Hot \
  --https-only true --min-tls-version TLS1_2 \
  --allow-blob-public-access false --allow-shared-key-access true

az storage account blob-service-properties update -g $RG --account-name $SA \
  --enable-versioning true \
  --enable-delete-retention true --delete-retention-days 30 \
  --enable-container-delete-retention true --container-delete-retention-days 30

KEY=$(az storage account keys list -g $RG -n $SA --query "[0].value" -o tsv)
az storage container create --account-name $SA --account-key "$KEY" -n $CONTAINER --public-access off
```

**Lifecycle rules.** Access-log exports are kept **6 years** (2,190 days) and never deleted earlier (HIPAA row 13).
Litestream removes its own snapshots after 30 days; with versioning on, the old versions of those would otherwise be
kept for ever, so they go after 30 days.

```bash
cat > lifecycle.json <<EOF
{ "rules": [
  { "enabled": true, "name": "access-log-6-years", "type": "Lifecycle",
    "definition": { "filters": { "blobTypes": ["blockBlob"], "prefixMatch": ["$CONTAINER/olympus-sync/access-log/"] },
      "actions": { "baseBlob": { "delete": { "daysAfterCreationGreaterThan": 2190 } },
                   "version":  { "delete": { "daysAfterCreationGreaterThan": 2190 } } } } },
  { "enabled": true, "name": "row-store-old-versions", "type": "Lifecycle",
    "definition": { "filters": { "blobTypes": ["blockBlob"], "prefixMatch": ["$CONTAINER/olympus-sync/rows/"] },
      "actions": { "version": { "delete": { "daysAfterCreationGreaterThan": 30 } } } } }
] }
EOF
az storage account management-policy create -g $RG --account-name $SA --policy @lifecycle.json
```

**Optional, stronger (decide before the rollout, not needed for the pilot):** an immutability policy, so not even the
storage key can delete an access-log month early. Azure sets such a policy per container, not per folder, and a locked
policy cannot be removed. So it needs a second container for the access log only, which the sidecar does not support
yet. Ask for it after the pilot if the HIPAA review wants it.

**The key.** Litestream 0.3 accepts only the storage account key, so the VM gets that key. It can read and change
everything in this storage account, which holds nothing else. Keep it only in `deploy/.env` on the VM (`chmod 600`).
To change it later: `az storage account keys renew -g $RG -n $SA --key key1`, put the new one in `.env`, then
`docker compose up -d`.

Print what `.env` needs, and copy it somewhere safe (a password manager), never into email or chat:

```bash
echo "AZURE_STORAGE_ACCOUNT=$SA"
echo "AZURE_STORAGE_KEY=$KEY"
echo "BACKUP_BUCKET=$CONTAINER"
echo "LITESTREAM_REPLICA_URL=abs://$SA@$CONTAINER/olympus-sync/rows"
```

## 6. DNS (at your domain's provider, 5 minutes plus waiting)

At the company where the practice's domain is registered (GoDaddy, Cloudflare, Microsoft 365, …) add:

| Type | Name | Value | TTL |
|---|---|---|---|
| A | `sync` (for `sync.yourpractice.com`) | the VM address from step 4 | 1 hour |

Check from Cloud Shell until it prints the VM address: `dig +short $DOMAIN`. Caddy can get its certificate only after
this works.

## 7. Docker on the VM (about 5 minutes)

The compose file needs Docker Engine 26 or later (a volume `subpath`), so install Docker's own packages, not Ubuntu's.

```bash
ssh olympus@<VM address>

sudo apt-get update && sudo apt-get install -y ca-certificates curl git
sudo install -m 0755 -d /etc/apt/keyrings
sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo $VERSION_CODENAME) stable" \
  | sudo tee /etc/apt/sources.list.d/docker.list > /dev/null
sudo apt-get update && sudo apt-get install -y docker-ce docker-ce-cli containerd.io docker-compose-plugin
sudo usermod -aG docker $USER && exit      # sign in again so the group applies
```

Check: `ssh` in again and `docker version --format '{{.Server.Version}}'` prints 26 or later.

## 8. Then

1. `README.md` *First deployment*: clone, `cp .env.example .env`, fill in `.env` with `BACKUP_KIND=azure` and the four
   values from step 5, `docker compose up -d --build`.
2. From your own computer: `bash deploy/check-tls.sh sync.yourpractice.com` ends with `TLS CHECK PASSED`.
3. Tick rows 1–6 of `hipaa-review-checklist.md` with this page as evidence.
4. `pilot.md`, from *The pilot copy*.

## What it costs and how to stop it

| Item | About, per month |
|---|---|
| VM Standard_B2s_v2, West US 3 | $30-35 |
| OS disk, 64 GB Standard SSD | $5 |
| Storage account (a few GB, versions, transactions) | $1–3 |
| Static public address | $3–4 |

Stop paying for everything at once (deletes the VM, disk and backups; only after the data is safe elsewhere):
`az group delete -n olympus-sync`. Stopping only the VM (`az vm deallocate`) keeps the disk and backups (about $10).
