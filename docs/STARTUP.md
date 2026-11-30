# Windows runtime preparation

Aquarium's small launcher verifies its embedded payload and prepares only replaceable program files in `%LOCALAPPDATA%/Aquarium/Runtime`. Saved app records and settings are separate. A cached runtime is reused only after its complete file list, lengths and SHA256 hashes match.

Version 0.16.1 retries Windows access/sharing/lock errors around runtime directory creation, publication and owned-stage cleanup for at most 3.9 seconds per operation. It does not change ACLs, request elevation, disable security software or reuse unverified files. Permanent denials still report an error. A cleanup denial cannot hide an earlier extraction/verification/publication failure; an incomplete replaceable stage may remain for review.

If preparation still fails, close Aquarium windows and retry the current published launcher. Check the path and error shown. A folder permission restriction or security policy needs its normal owner/administrator review; repeated access denial is not evidence that the app can safely override it. Do not remove Aquarium's saved profiles to repair a program cache. Runtime cleanup in Aquarium separately previews replaceable old caches; it does not treat app records, games or saves as cache.

Regression checks use inert generated payloads. They cover cold/warm extraction, corrupt/unlisted runtime repair, digest/path/size refusals, bounded temporary locks, permanent denials and preservation of the primary error during failed cleanup. Those tests do not independently identify the cause of an access-denied report on another computer.
