# Publishing a fileshrd release

The updater reads stable releases from **kurrybro/fileshrd**. The repository must be public. Forks should set their own owner, numeric account ID, repository, asset names and release workflow before distributing builds.

## Recommended process

1. Commit and push the intended changes to **main**. For the first release, use **2.1.0**. For later releases, increase the number. Keeping [VERSION](../VERSION) in sync also makes local builds report the published version.
2. In the GitHub repository, open **Actions → Prepare release → Run workflow**. Use branch **main**, type the number without the initial v, and run it. The workflow uses the number for the Windows version and adds the v to the tag.
3. Wait for a green check. Open **Releases** and edit the draft. Confirm both **fileshrd.exe** and **SHA256SUMS** are attached. Add release notes. Leave **pre-release** unchecked, select **Set as latest release** if shown, then click **Publish release**.
4. Check the [latest release](https://github.com/kurrybro/fileshrd/releases/latest) in a signed-out browser. Its tag should match the executable version. A lower version of fileshrd with the updater can now find it via **About → Check for updates**.

The [workflow](../.github/workflows/release.yml) uses the built-in GitHub Actions token to create the draft. No personal access token belongs in the source. If it reports a permissions error, check the workflow log and the repository’s Actions policy. If a draft already exists for your tag, edit that draft.

## What counts as an update?

- Use a new tag such as **v2.1.1** for each update. Replacing a file under an existing tag cannot trigger an upgrade. Use a higher patch number even when reverting a change.
- The updater uses GitHub’s latest stable release endpoint. Drafts, pre-releases, missing or mismatched assets and downgrades are ignored or rejected. A normal commit does not release anything.
- The built-in source ZIP and tarball are for developers. The updater reads the **fileshrd.exe** asset itself. Keep that exact name. Its GitHub-provided digest is used for verification.
- If a stable release is published directly with a valid v-prefixed tag and no executable, the workflow can build and attach the app after publication when GitHub permits changes to the release. For immutable releases, always prepare the draft first.
- To publish by hand, run `.\build.ps1 -Test -Version 2.1.0` with your release number and attach **dist/fileshrd.exe** and **dist/SHA256SUMS** before publishing the matching tag. Only distribute builds from a commit you trust.

## Useful GitHub documentation

[Run an Actions workflow](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow) · [Create and manage releases](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository) · [Release API](https://docs.github.com/en/rest/releases/releases)
