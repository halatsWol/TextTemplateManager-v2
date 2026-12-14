# Official paste profiles

The official paste profiles of [TextTemplateManager](https://github.com/halatsWol/TextTemplateManager-v2), one folder per id. `profiles/` is where they are edited, `signed/` holds the versions built and signed from it, which the app uses, and `catalog/` the signed list the app checks for updates. This branch shares no history with the app's code.

## Changing a profile

1. Edit the files in `profiles/<id>/`. Leave its version at `0.0.0` and don't touch `signed/`: both are done by the workflow.
2. Commit. The message is a title, the commands and comments, with an empty line between them:

   ```text
   teams lists, new jira profile

   add: marflow.profile-one, marflow.profile-two
   minor-update: marflow.profile-three
   test: marflow.profile-four
   delete: marflow.profile-five

   lists in teams lost their indent
   ```

3. Push. **Sign profiles** works out the versions, builds the named profiles and checks them with the app's engine; one failure stops the whole push.
4. Read the run's summary and the commits it links, then approve it under **Review deployments**. The workflow signs the profiles, commits them to `signed/` and the new catalog to `catalog/`, and starts the app's **Website** workflow, which puts the catalog online.

Approve only commits you know: the approval is what makes a profile official.

| Command | Version |
| --- | --- |
| `test:` | new profile 0.1.0, a 0.x one the next 0.x |
| `add:` | new profile or 0.x one 1.0.0; an error from 1.0.0 on |
| `patch-update:` | 1.2.3 to 1.2.4 |
| `minor-update:` | 1.2.3 to 1.3.0 |
| `major-update:` | 1.2.3 to 2.0.0 |
| `delete:` | removes the profile from `profiles/`, `signed/` and the catalog; added again later, it starts at the next major version |

- Each command has its own line, all of them can be in one commit, and a profile is named only once.
- The comments are the release notes of the versions the commit makes, shown in the app (always for a major update). Write them for users.
- Commands and comments are both optional. Without commands nothing is built or signed; the changes wait in `profiles/` until a later commit names the profile.
- A profile that isn't named stays as it is in `signed/`, changed or not.
- The commands of all commits in a push count, the newest one for a profile. A failed push has built nothing: fix it and push a commit with the commands again (`git commit --allow-empty` if there is nothing to fix in the files).
- Pushes can wait for approval side by side and be approved in any order: each signs on top of what the others signed, with only its own commands. A profile that a later push changed isn't signed by the earlier one, whose check saw the older files: push its command again.
- `pwsh -File Sign-Profiles.ps1 -Check` shows the result before the push.
- Tests go in `profiles/<id>/tests/`: `NAME.html` is the template, `NAME.expected.html` (`.txt` or `.rtf` for a profile that fills that slot) what the profile must make of it.

## Catalog

`catalog/` is served at `https://software.kmarflow.com/TextTemplateManager-v2/profiles/`. The app loads it when the update check is on or on **Check now**.

- `catalog.json` lists every profile in `signed/` with all versions signed since, newest first, each with its `formatVersion`, `minAppVersion`, size, SHA-256 and release notes; `catalog.signature.json` signs its exact bytes.
- `<id>/<id>_<version>.ttmprofile` is the download of each version, made once when it is signed and never changed again: apps check it by the SHA-256 listed.
- `Sign-Profiles.ps1` keeps it up to date; never edit it by hand. A push whose catalog doesn't match `signed/` and `revoked.json` gets it signed again, also without commands.

### Revoking

`revoked.json` holds the revocations still in force; the catalog carries them all.

```json
{ "versions": [ { "id": "marflow.html", "version": "1.2.0" } ], "keys": [ "main-2026" ] }
```

- A revoked version is removed from the catalog. Apps no longer install it; one that is installed stays in use.
- A revoked key fails everything it signed, installed or not, and the catalog drops those versions. Only the backup key may revoke a key: sign on this PC with `Sign-Profiles.ps1 -KeyFile <backup .pfx>` and push the result. Then sign everything again with a new main key (see below).
- Never take a revocation out again while apps may still have it.

## Keys

`keys.json` holds the public keys by id. The app has its own copy in `ProfileTrust.cs`.

| Key | Where the private part is |
| --- | --- |
| Main | Secret `PROFILE_SIGNING_KEY` of the environment `profile-signing`; a copy as a password-protected `.pfx` |
| Backup | Password-protected `.pfx`, offline, never at GitHub |

- `New-ProfileKeys.ps1 -OutDir <folder>` makes both keys, once.
- `Set-SigningSecret.ps1 -KeyFile <main .pfx>` writes the GitHub secret, also when it has to be made again.
- `New-ProfileKeys.ps1 -OutDir <folder> -Only main` makes a new main key.
- `Sign-Profiles.ps1 -KeyFile <.pfx>` signs on this PC, for when the main key or GitHub isn't available.

## Signing everything again with a new key

**Actions ▸ Sign profiles ▸ Run workflow** signs every profile in `signed/` again, as it is there, with the next minor version (1.2.3 to 1.3.0, test profiles 0.2.0 to 0.3.0). Changes waiting in `profiles/` aren't included. It needs the same approval as a push.

1. Make the new key with `New-ProfileKeys.ps1 -Only main`. The old one stays in `keys.json` for now: a profile is only signed again if its old signature is good.
2. Release an app version that has the new public key in `ProfileTrust.cs`. Apps without it refuse the new versions and keep the ones they have.
3. Push `keys.json` and write the new key into the secret with `Set-SigningSecret.ps1`.
4. Run the workflow and approve it.
5. Remove the old key from `keys.json` and push.
