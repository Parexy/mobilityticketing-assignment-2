# Cloud Storage: evidence

## Setup

The lab ran in PowerShell 7.6.10 on Windows. The commands below were run from the repository root.

| Command | Result | Exit code |
| --- | --- | --- |
| `dotnet --list-sdks` | 9.0.304, 10.0.115 and 10.0.401 | — |
| `docker compose version` | v5.8.1 | — |
| `docker compose up -d postgres object-store` | Created both data volumes and started both containers. | — |
| `docker compose ps` | PostgreSQL was healthy on port 25411. The object store was running on port 19011. | — |
| `s3 s3api list-buckets` | `"Buckets": []` | 0 |
| `s3 s3api create-bucket --bucket $LabBucket` | `"Location": "/mobility-archive-lab"` | 0 |
| `s3 s3api put-bucket-versioning --bucket $LabBucket --versioning-configuration Status=Enabled` | Completed without output. | 0 |
| `s3 s3api get-bucket-versioning --bucket $LabBucket` | `"Status": "Enabled"` | 0 |
| `dotnet build src/MobilityTicketing.Reports` | Application, Infrastructure and the CLI built for `net8.0` in 2.8 seconds. | 0 |
| `report --help` | Listed `publish`, `stage`, `recover` and `verify`. | 0 |

A dash means the exit code was not recorded. The export destination is `mobility-archive-lab/validation-exports/2026-11-20/validations.jsonl`.

## Experiments

| Scenario | Prediction | Command, result and exit status | What changed in the catalogue and bucket? |
| --- | --- | --- | --- |
| Publish the original | R-001 should show up in the catalogue with 3 rows. | `report publish R-001 fixtures/validations-v1.jsonl` returned `Saved R-001` (exit 0). `show_reports` and `versions` both returned exit 0. | The catalogue showed R-001 with 3 rows and no predecessor. Its version ID matched the only version in S3. |
| Interrupt after staging a correction | Staging R-002 should add a version to S3. Verification should return UnknownReport until recovery saves the report. | `report stage R-002 fixtures/validations-v2.jsonl` returned `53998903-13df-4162-8a8f-c0965dabf1c9` (exit 0). `show_reports` and `versions` both returned exit 0. `report verify R-002` returned `UnknownReport` (exit 3). | S3 showed two versions of the same key. R-002 was the latest, but only R-001 showed up in the catalogue. Staging stopped after writing the receipt. |
| Recover with a mismatched receipt | Recovery should stop when the checksum in the receipt is wrong. | After setting the receipt checksum to 64 zeros, `report recover R-002 R-001` returned `Recovery failed: Mismatch` (exit 1). Both `show_reports` and `versions` returned exit 0. | Only R-001 showed up in the catalogue. The two version IDs stayed the same. |
| Recover with a nonexistent predecessor | R-999 does not exist, so the catalogue write should fail. | `report recover R-002 R-999` returned `23503: insert or update on table "reports" violates foreign key constraint "reports_supersedes_fkey"` (exit 1). `show_reports` and `versions` both returned exit 0. | This time the checksum passed. The write failed because R-999 did not exist. R-001 was still the only published report, and the staged version was still in S3. |
| Recover and repeat recovery | Running recovery twice should leave two reports and two versions. | `report recover R-002 R-001` returned `Saved R-002` twice (exit 0 both times). After each call, `show_reports` and `versions` both returned exit 0. | The first call saved R-002 with 4 rows, the version ID from the receipt and R-001 as its predecessor. After the second call, both catalogue rows looked the same. Neither call added an S3 version. |
| Verify the original after the correction | Both reports should match their own versions. | `report verify R-001` and `report verify R-002` each returned `Matches` (exit 0). | R-001 still matched the three-row export even though the four-row correction was now the latest version. |
| Verify with object storage stopped | The catalogue should still show R-001, but reading the export should fail. | `docker compose stop object-store` succeeded (exit 0). `show_reports` listed both rows (exit 0). `report verify R-001` returned `ReadFailed` (exit 5). After `docker compose start object-store` (exit 0), `s3 s3api head-bucket --bucket $LabBucket` succeeded (exit 0) and `report verify R-001` returned `Matches` (exit 0). | The catalogue still had the version ID. With S3 down, there were no bytes to hash or rows to count. The failed read alone could not show whether the export had changed. Once S3 was back up, R-001 matched again. |
| Verify with PostgreSQL stopped | The app should fail when it tries to look up R-001. | `docker compose stop postgres` stopped the database (exit 0). `versions` listed both versions (exit 0). `report verify R-001` returned `CatalogueReadFailed` (exit 4). | S3 still listed both versions. This time the app failed at the catalogue lookup (exit 4). With S3 down, it had found the report and failed when reading the bytes (exit 5). |
| Restart both services | Both reports should verify again. | `docker compose up -d --wait postgres object-store` succeeded (exit 0). `docker compose ps` showed both services up and PostgreSQL healthy (exit 0). `report verify R-001` and `report verify R-002` each returned `Matches` (exit 0). | `show_reports` (exit 0) listed R-001 with 3 rows and R-002 with 4. R-002 still pointed back to R-001. `versions` (exit 0) showed the same two IDs, with R-002 still the latest. |

## Version IDs and row counts

| Report | Version ID | Measured rows | SHA-256 |
| --- | --- | --- | --- |
| R-001 | `972613f1-ca7e-43d2-a22b-11635cd6dba3` | 3 | `e94213959361fb09767d264c4afe218410c7e268f7ba865e7fcfcb4a75e19878` |
| R-002 | `53998903-13df-4162-8a8f-c0965dabf1c9` | 4 | `f01a6281684dfd94c27d0c57292cc0987b29bb67c928fa9ab6585cbaf3f1826a` |

The original R-002 receipt showed 4 rows and the checksum above. After the mismatch test, the backup was copied back to `receipts/R-002.json`. `(Get-FileHash $ReceiptPath).Hash -eq (Get-FileHash $BackupPath).Hash` returned `True`.

## An additional check

**Prediction.** R-002 already has R-001 as its predecessor. Leaving it out on the next recovery should give `ReportConflict` and keep the original row.

**Result.** `report recover R-002` returned `ReportConflict` (exit 1). `show_reports` (exit 0) still showed R-001 with 3 rows and R-002 with 4. R-002 kept R-001 as its predecessor. `versions` (exit 0) showed the same two IDs, with R-002 still the latest.

## Storage decision

PostgreSQL holds the validation records and the catalogue of published reports. For this lab, the CLI reads the export from a fixture and the workflow uploads those bytes to S3. The receipt keeps the report ID, bucket, key, version ID, checksum and row count so recovery can pick up from there.

```mermaid
flowchart TD
    CLI["CLI reads fixture"] --> W["Application: ReportWorkflow"]
    W --> R["IUploadReceipts"]
    W --> S["IReportObjectStore"]
    W --> C["IReportCatalogue"]
    R --> RA["UploadReceipts: local file"]
    S --> SA["S3ReportObjectStore: S3 version"]
    C --> CA["ReportCatalogue: PostgreSQL"]
    SA -.->|"Possible crash after PUT, before receipt is filled"| RA
    CA --> P["Catalogue commit publishes report"]
```

Application defines the three interfaces in `Ports.cs`, and Infrastructure implements them. A report is published when its catalogue row commits. Looking up R-001 gives the bucket, key and version ID for the three-row export. R-002 uses the same key but has its own version ID.

### Safe retries

| Failure | What may already exist | What the caller sees and can retry |
| --- | --- | --- |
| PUT fails or its response is lost | An empty reservation exists. S3 may already have accepted the upload. | Staging fails. Check the versions at the key before clearing the reservation or issuing another PUT. |
| Catalogue write fails with a complete receipt | The uploaded version exists. A lost commit response can also leave a saved catalogue row. | Recovery returns an error or the caller misses the response. Retry recovery using the receipt. Correct an invalid predecessor before retrying. |
| Process stops after upload and before the receipt is complete | S3 may hold the export while the receipt is empty or incomplete. | The caller gets no success response. The reservation blocks a fresh upload. Identify the exact version before repairing the receipt and resuming recovery. |

On the second recovery, the catalogue already had R-002. The bucket, key, version ID, checksum, row count and predecessor all matched the saved row, so the same command succeeded again.

### Access and retention

An API should check the caller’s permission to read the requested report ID before resolving the object version. The reporting service needs `s3:PutObject` and `s3:GetObjectVersion` on the export prefix.

A cleanup job needs to check the bucket, key and version ID against both the catalogue and the receipts. R-001 has an older version, but the catalogue still points to it. A version with a complete receipt and no catalogue row may still be waiting for recovery. Receipts can also remain after publication. If the receipt is empty, the upload may still be running or may have stopped before the version ID was written. That needs checking before deleting anything.
