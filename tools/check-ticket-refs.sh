#!/bin/sh
# Checks that commit messages name the ticket(s) they resolve.
# Used by the commit-msg hook (.githooks/commit-msg) and by CI (.github/workflows/ticket-refs.yml),
# so both apply exactly the same rule.
#
#   sh tools/check-ticket-refs.sh --file <message file>     one message (commit-msg hook)
#   sh tools/check-ticket-refs.sh --range <base>..<head>    every commit in the range (CI)
#   sh tools/check-ticket-refs.sh --commit <sha>            one existing commit (CI)
#
# A message passes when it contains a ticket reference: #123, owner/repo#123, Fixes #123, Refs owner/repo#123.
# Exceptions: subjects starting with "Merge ", "Revert ", "fixup!", "squash!", "amend!", Dependabot subjects
# ("Bump ", "build(deps"), commits by dependabot[bot] or github-actions[bot] (range/commit mode), and the
# escape token [no-ticket] anywhere in the message (rare: see CONTRIBUTING.md).
#
# Written with pipelines only (no command substitution), so it also runs in restricted Windows shells.

REF_RE='([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)?#[0-9]+'
EXEMPT_SUBJECT_RE='^(Merge |Revert |fixup!|squash!|amend!|Bump |build\(deps)'
EXEMPT_AUTHOR_RE='^(dependabot\[bot\]|github-actions\[bot\])$'

# The message being checked, without git's comment lines ("# ..." and a bare "#")
# and without everything below the scissors line of `git commit -v`.
message() {
    if [ -n "$MSG_FILE" ]; then cat "$MSG_FILE"; else git log -1 --format=%B "$MSG_SHA"; fi |
        sed -e '/^# -* >8 -*$/,$d' -e '/^#$/d' -e '/^# /d'
}

# Returns 0 when the current message (MSG_FILE or MSG_SHA) is fine.
message_ok() {
    if [ -n "$MSG_SHA" ] && git log -1 --format=%an "$MSG_SHA" | grep -qE "$EXEMPT_AUTHOR_RE"; then return 0; fi
    if message | sed -e '/^[[:space:]]*$/d' | head -n 1 | grep -qE "$EXEMPT_SUBJECT_RE"; then return 0; fi
    if message | grep -qF '[no-ticket]'; then return 0; fi
    if message | grep -qE "$REF_RE"; then return 0; fi
    return 1
}

hint() {
    cat >&2 <<'EOF'
Every commit names the ticket(s) it resolves - in the subject or the body, for example:
    Refs #123            work on an issue of this repository
    Fixes #123           closes it when merged into main
    Refs owner/repo#45   an issue of another repository
Only for the rare commit without any ticket, add [no-ticket] to the message.
See CONTRIBUTING.md, section "Ticket references".
EOF
}

# check_commit <sha>: prints an error line for a commit without reference.
check_commit() {
    MSG_FILE=; MSG_SHA=$1
    if message_ok; then return 0; fi
    printf '::error::Commit '; git log -1 --format='%h %s' "$1" | tr -d '\n'; echo ' has no ticket reference.'
    return 1
}

case "$1" in
    --file)
        [ -f "$2" ] || { echo "check-ticket-refs: message file '$2' not found" >&2; exit 2; }
        MSG_FILE=$2; MSG_SHA=
        if ! message_ok; then
            echo "Commit rejected: the message has no ticket reference." >&2
            hint
            exit 1
        fi
        ;;
    --commit)
        git rev-parse -q --verify "$2^{commit}" >/dev/null || { echo "check-ticket-refs: unknown commit '$2'" >&2; exit 2; }
        check_commit "$2" || { hint; exit 1; }
        echo "Commit $2 names a ticket (or is an allowed exception)."
        ;;
    --range)
        git rev-list "$2" >/dev/null || exit 2
        git rev-list "$2" | {
            fail=0; count=0
            while read -r sha; do
                count=$((count + 1))
                check_commit "$sha" || fail=1
            done
            if [ $fail -ne 0 ]; then hint; exit 1; fi
            echo "All $count commit(s) in $2 name a ticket (or are an allowed exception)."
        }
        ;;
    *)
        echo "usage: check-ticket-refs.sh --file <msgfile> | --range <base>..<head> | --commit <sha>" >&2
        exit 2
        ;;
esac
