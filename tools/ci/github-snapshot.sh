#!/bin/sh
# Baut den Snapshot für den GitHub-Spiegel: Branch `snapshot` ohne Eltern-Commit mit dem Baum dieses Checkouts, ohne die
# CLAUDE.md-Dateien und ohne die internen Plan-Notizen (docs/plans/, docs/workpackages/). Dasselbe Skript läuft in
# `privacy-gate` (prüft danach den Baum von HEAD) und in `mirror:github` (pusht ihn), beide sehen also genau denselben Stand.
# Bricht mit exit 1 ab, wenn im Index noch etwas liegt, das nicht nach GitHub gehört: eine CLAUDE.md, eine Plan-Notiz,
# eine Datei unter .claude/ außer verify.js oder der Hostname der GitLab-Instanz (kommt aus CI_SERVER_HOST, steht also
# nirgends im Repo).
set -eu

: "${CI_SERVER_HOST:?CI_SERVER_HOST fehlt (nur in der CI oder von Hand gesetzt)}"

git checkout -q --orphan snapshot
# --orphan behält den Index: ohne `git add` bleibt der Baum genau der des Pipeline-Commits.
git ls-files -z -- '*CLAUDE.md' | xargs -0 -r git rm --cached -q --
git rm --cached -r -q --ignore-unmatch -- docs/plans docs/workpackages

fail=0
claude_md="$(git ls-files -- '*CLAUDE.md')"
if [ -n "$claude_md" ]; then
  echo "ERROR: CLAUDE.md im Snapshot:"; echo "$claude_md"; fail=1
fi
plans="$(git ls-files -- docs/plans docs/workpackages)"
if [ -n "$plans" ]; then
  echo "ERROR: Plan-Notizen im Snapshot:"; echo "$plans"; fail=1
fi
dot_claude="$(git ls-files -- .claude | grep -v -x '.claude/verify.js' || true)"
if [ -n "$dot_claude" ]; then
  echo "ERROR: Dateien unter .claude/ im Snapshot (erlaubt ist nur .claude/verify.js):"; echo "$dot_claude"; fail=1
fi
hosts="$(git grep --cached -I -l -i -F -e "$CI_SERVER_HOST" || true)"
if [ -n "$hosts" ]; then
  echo "ERROR: Hostname der GitLab-Instanz im Snapshot:"; echo "$hosts"; fail=1
fi
[ "$fail" = 0 ] || exit 1

git -c user.name="${GITLAB_USER_NAME:-snapshot}" -c user.email="${GITLAB_USER_EMAIL:-snapshot@example.org}" \
  commit -q -m "ohrenzeuge ${CI_COMMIT_TAG:-${CI_COMMIT_SHORT_SHA:-snapshot}}"
echo "snapshot $(git rev-parse HEAD): $(git ls-files | wc -l) Dateien"
