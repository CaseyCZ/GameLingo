# Windows release gate — BLOCKED

Scope: feature/windows-release; Master and mobile releases are unchanged.

| Gate | Status |
|---|---|
| Candidate CI + package hash verification | Pending exact candidate |
| Transitive dependency advisories and remediation | Pending inventory and review |
| Complete licenses, notices, native binaries and asset rights | Blocked: prediction models and remaining license review; Xceed removal pending CI |
| Corresponding source for published artifact | Pending exact commit and build evidence |
| Authenticity | Unsigned development installer; SHA-256 is not publisher signing |
| Physical acceptance A01–A19 | Not run |
| Approved GameLingo UI and Czech/Slovak/English | Incomplete physical UI verification |
| Windows-only publishing without shared cleanup conflicts | Blocked |
| Stable public release | **NOT APPROVED** |

Use Actions artifacts for restricted development testing only. Do not invoke
the shared publishing workflow to publish this branch. No release job is enabled
for Windows-only distribution. Review each blocker, exact candidate and evidence
before enabling publication; do not set stable status based on a passing compile.
