# GitHub snapshot mirror, privacy cleanup, brand-free texts and site/ folder

Implementation plan: [2026-12-05-github-mirror-site](../plans/2026-12-05-github-mirror-site.md)

## Goal

Make the repo publishable to the existing public GitHub repo `RenNagasaki/Ohrenzeuge` as a parentless snapshot
mirror, and give it a `site/` folder (type `oss`, schema 1) so the project website takes the Ohrenzeuge page
content from this repo. Along the way the CI is brought up to standard (one full verify job that every
deploy and mirror job depends on), so the repo becomes "qualified CI" (`ci-verify: full`).

## Starting point

- `.gitlab-ci.yml` has stages test/image/smoke/publish/deploy (`test:dotnet`, `test:frontend`, `build:image`,
  `smoke:image`, `publish:image`, `deploy:cluster`), no mirror, no privacy gate, no site-check include.
- `node "$CLAUDE_CONFIG_DIR/tools/privacy-scan.js" . --tree HEAD` reports 12 blocks: `.gitlab-ci.yml` (deploy
  job comments and the hard-coded cluster project path), `README.md` (LAN IP examples), `docs/BETRIEB.md:25`
  (deploy row), `CLAUDE.md` (dropped from the snapshot anyway).
- Public texts name the commercial card game the project is modelled on: `README.md:3`, `docs/SPEC.md` (3
  places), the header comments of `src/Ohrenzeuge.Web/wwwroot/app.js` and `reference/prototype/app.js`, and a
  UI string in `src/Ohrenzeuge.Web/wwwroot/rooms.js` (rules dialog).
- No `site/`. App icons exist in `src/Ohrenzeuge.Web/wwwroot/icons/` (`icon-512.png`, 512 x 512 RGB).
- `LICENSE.md` is the unchanged AGPL-3.0 text; README names "v3.0" with no "or later" clause.
- Root `CLAUDE.md` is about 53k characters, over the 25k budget of the global rule.
- Reference for the mirror: `private/unduck` (`.gitlab-ci.yml`, `tools/ci/github-snapshot.sh`, `.gitleaks.toml`).

## Scope

1. **CI (T1):**
   - Include `tools/ci/privacy-gate.gitlab-ci.yml` (with `PRIVACY_SCAN_MODE: tree`, `before_script` builds the
     snapshot) and `tools/ci/site-check.gitlab-ci.yml` from `private/claude`.
   - Stages become `[test, image, smoke, publish, deploy, privacy, mirror]`; existing jobs keep their behaviour.
   - `test:dotnet` and `test:frontend` are replaced by one job `test:verify` that runs `node .claude/verify.js`
     without `VERIFY_LEVEL` (full) in the .NET SDK image with a pinned Node 24 from nodejs.org; it keeps the NuGet
     cache. Image, smoke, publish and deploy stay stage-ordered behind it.
   - Job `gitleaks` (stage `privacy` with `needs: []`, so it starts at once but never holds back image/smoke/publish/deploy; `.gitleaks.toml` with `useDefault = true`, allowlist only for
     proven false positives with a reason).
   - Job `mirror:github:` at column 0, `needs: [test:verify, gitleaks, privacy-gate]`, default branch and tags,
     pushes the snapshot to `main` with `--force` and tags without force, credentials only through the git
     credential helper from `GITHUB_USER`/`GITHUB_PAT`. Never `push --mirror`.
   - `tools/ci/github-snapshot.sh` adapted from Unduck (orphan branch, drops every `CLAUDE.md` and everything
     under `docs/plans/` and `docs/workpackages/` (internal planning notes), fails when any of those remain, on
     files under `.claude/` other than `verify.js` and on the GitLab host name).
   - `test:verify` checks the Node tarball against the release's `SHASUMS256.txt` before unpacking.
   - `.dockerignore` gets `**/CLAUDE.md` so no internal notes can land in the image.
   - `deploy:cluster` takes the cluster project from the CI variable `DEPLOY_TRIGGER_PROJECT` (URL-encoded path
     or numeric id) and fails with a clear message when it is empty; comments neutral, no host or project path.
2. **Privacy cleanup (T1, T2):** neutral wording in `.gitlab-ci.yml`, `docs/BETRIEB.md` (job table, CI
   prerequisites, no own host, project path or group names), `README.md` LAN examples with `192.0.2.20`.
3. **Brand-free texts (T2):** reword the five places to describe Ohrenzeuge as an own music guessing game
   (hear a song, guess the year, build a timeline). The README licence line names AGPL-3.0-only (version 3 only).
   The `rooms.js` rules string changes wording only, stays
   German; `OZ_VERSION` goes up by one.
4. **site/ (T3):** `meta.json` (`schema 1`, `type oss`, `slug ohrenzeuge`, `name Ohrenzeuge`, `platforms
   ["Web"]`, `license AGPL-3.0-only`, `links.source`/`links.issues` on the GitHub repo, no `links.play`,
   `icon icon.png`), `images/icon.png` (from `wwwroot/icons/icon-512.png`, metadata stripped), `de.md` ("du")
   and `en.md` with identical sections: features, how it works, requirements, install (self-hosting with
   Docker: build the image yourself from `docker/Dockerfile`, set `OZ_IMAGE` to that local tag, run
   `docker/docker-compose.yml` per `docs/BETRIEB.md`; the compose file expects a MusicKit key file, so the
   requirements name an Apple Developer account for it), optional FAQ. Only facts from the repo.
5. **CLAUDE.md (T4):** add the marker `ci-verify: full`, document the mirror, `site/`, `test:verify`,
   `DEPLOY_TRIGGER_PROJECT` and the brand rule; split the file by directory into sub-files (verbatim move by
   script) so the root is <= 25k and each sub-file <= ~15k. Never a `CLAUDE.md` under `wwwroot/` (static files
   are served); frontend notes go to sub-files outside `wwwroot/`.

## Out of scope

- Changing game behaviour, API, editions or tests' expectations.
- Renaming the prototype name in `reference/` (it is not the commercial brand).
- Snugshelf, Bookend, other website content areas.
- Pushing, creating CI variables or allowlists (operator setup, listed in the report).
- Screenshots in `site/` (optional; none without a clean, personal-data-free capture).
- Moving the target framework off .NET 9 (out of support since 2026-11-10; own task).
- The GitLab group path in `docker/docker-compose.yml` and `docs/BETRIEB.md` registry examples (not a host,
  the privacy scan does not flag it; the public install text tells users to build the image themselves).

## Acceptance criteria

- [x] `git grep -i` for the commercial brand name finds nothing in the committed plan-branch tree outside `CLAUDE.md` files.
- [x] Privacy scan of the snapshot is clean: in a temporary clone of the plan branch head (all work committed), `tools/ci/github-snapshot.sh`
      (with `CI_SERVER_HOST` set to the GitLab host) succeeds, the snapshot holds no `CLAUDE.md` and nothing under
      `docs/plans/` or `docs/workpackages/`, and `privacy-scan.js . --tree HEAD` reports 0 blocks.
- [x] `gitleaks dir` with `.gitleaks.toml` over `git archive HEAD` of the plan branch head reports no leaks.
- [x] `.gitlab-ci.yml` parses as YAML, `glab ci lint` passes (or is reported as not checkable with the reason),
      `mirror:github:` sits at column 0, no `--mirror`, `GITHUB_PAT` appears only in the credential helper line,
      and `mirror:github` needs `test:verify`, `gitleaks` and `privacy-gate`.
- [x] `deploy:cluster` uses `$DEPLOY_TRIGGER_PROJECT` and exits non-zero with a message when it is empty;
      `test:verify` runs `node .claude/verify.js` without `VERIFY_LEVEL` and checks the Node tarball hash;
      `gitleaks` is not in a stage before `image`; `.dockerignore` contains `**/CLAUDE.md`.
- [x] `node "$CLAUDE_CONFIG_DIR/tools/site-check.js" .` reports `site-check: clean` (warnings reviewed by hand)
      and the manual checklist of `rules/site-folder.md` is ticked in the report.
- [x] `site/meta.json` has no `links.play`, license `AGPL-3.0-only`, icon PNG square >= 512 px without metadata.
- [x] `OZ_VERSION` is 56 and the rooms rules text keeps its meaning (timeline, 10 cards win) without the brand.
- [x] README licence line says AGPL-3.0-only.
- [x] Root `CLAUDE.md` <= 25k characters with the line `ci-verify: full`; every sub-file <= ~15k; none under `wwwroot/`; every
      non-empty line of the old file lands exactly once (script check).
- [x] Green `VERIFY_LEVEL=quick node .claude/verify.js` on exactly the final tree.

## Post-merge checks

- rennagasaki.dev: `npx tsx scripts/build/build.ts --fetched=<scratch>/fetched --out=<scratch>/out` with a
  copy of this repo's `site/` under `projects/ohrenzeuge`; `/de/ohrenzeuge` and `/en/ohrenzeuge` render the
  site/ texts without build warnings for this entry.
- rennagasaki.dev (separate small change, own OK and commit question there): trim the seed
  `content/projects/ohrenzeuge` to presentation + required fields like Unduck/Bookend (texts, license, icon
  as placeholders; drop `playUrl`), add Ohrenzeuge to the CLAUDE.md list of site/-sourced entries and update
  its Backlog line.
- After the user's push: origin/main pipeline green (ci-watch), with the operator setup below in place.
- Read-only look at the GitHub repo via `gh api` (branches, tags, protection, issues), reported to the user.

Operator setup before the push (the user does this, not the plan): CI variables `WEBSITE_PROJECT`,
`DEPLOY_TRIGGER_PROJECT`, `GITHUB_USER`/`GITHUB_PAT` available to this project; the website project in this
project's job-token allowlist; this project allowed to read `private/claude` (privacy-gate and site-check);
this project still in the cluster repo's job-token allowlist. If `GITHUB_PAT` is a protected variable, protect
the tags `v*` too (otherwise tag mirroring fails); `WEBSITE_PROJECT` stays unprotected. Check the GitHub repo
before the first push: no branch protection on `main` that forbids force pushes, issues enabled; leftover
branches and tags there are not touched by the snapshot (only `main` and new tags). A missing
`DEPLOY_TRIGGER_PROJECT` fails `deploy:cluster` and therefore also skips the `.post` site-check/update-website jobs.

## Open questions

None. Decided 2026-12-05: license `AGPL-3.0-only`; missing `DEPLOY_TRIGGER_PROJECT` fails the deploy job
visibly; the CI upgrade to a full verify job belongs to this plan.
