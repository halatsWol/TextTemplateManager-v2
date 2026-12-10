# Official paste profiles

The official paste profiles of [TextTemplateManager](https://github.com/halatsWol/TextTemplateManager-v2), one folder per id. `profiles/` is where they are edited, `signed/` holds the versions built and signed from it, which the app uses. This branch shares no history with the app's code.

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
4. Read the run's summary and the commits it links, then approve it under **Review deployments**. The workflow signs the profiles and commits them to `signed/`.

Approve only commits you know: the approval is what makes a profile official.

| Command | Version |
| --- | --- |
| `test:` | new profile 0.1.0, a 0.x one the next 0.x |
| `add:` | new profile or 0.x one 1.0.0; an error from 1.0.0 on |
| `patch-update:` | 1.2.3 to 1.2.4 |
| `minor-update:` | 1.2.3 to 1.3.0 |
| `major-update:` | 1.2.3 to 2.0.0 |
| `delete:` | removes the profile from `profiles/` and `signed/`; added again later, it starts at the next major version |

- Each command has its own line, all of them can be in one commit, and a profile is named only once.
- Commands and comments are both optional. Without commands nothing is built or signed; the changes wait in `profiles/` until a later commit names the profile.
- A profile that isn't named stays as it is in `signed/`, changed or not.
- The commands of all commits in a push count, the newest one for a profile. A failed push has built nothing: fix it and push a commit with the commands again (`git commit --allow-empty` if there is nothing to fix in the files).
- `pwsh -File Sign-Profiles.ps1 -Check` shows the result before the push.
- Tests go in `profiles/<id>/tests/`: `NAME.html` is the template, `NAME.expected.html` (`.txt` or `.rtf` for a profile that fills that slot) what the profile must make of it.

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
