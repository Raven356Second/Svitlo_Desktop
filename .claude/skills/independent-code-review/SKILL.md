---
name: independent-code-review
description: Run an independent code review through a fresh subagent that had no part in writing the code. Checks that no tests were deleted or loosened, scans for critical and high security vulnerabilities and alerts the human immediately, and flags code that was copied when an existing method could have been reused. Use this skill whenever the user asks for a code review, review of a diff, branch, commit or pull request, says "review my changes" or "is this ready to merge", or when code you wrote is about to be committed, pushed or merged, even if the user does not say "subagent" or "independent".
---

# Independent code review

A review is only worth something if the reviewer did not write the code. Whoever wrote the code, including you in this session, is biased toward believing it is correct. So the review is always done by a separate subagent with a fresh context, and you act as the messenger.

## Rules that never bend

1. **The review is done by a separate subagent**, never by you. Launch a new subagent for every review round, including re-reviews after fixes. Never reuse a subagent that wrote or fixed the code, and never review the code yourself, even "just a quick look". If you cannot launch a subagent, stop and tell the user that an independent review is not possible in this environment. Do not fall back to reviewing it yourself.
2. **The reviewer checks four things, always:** test loosening or deletion, critical and high vulnerabilities, reuse instead of copy, and (as a side effect of reading the code) obvious correctness problems. The detailed checklist is in `references/review-checklist.md`.
3. **Critical and high vulnerabilities are escalated at once.** See "Escalation" below.

## How to run a review

### 1. Prepare what the reviewer receives

Give the subagent only what a human reviewer would get:

- the **base ref** to compare against (for example `main`, `origin/main`, or a commit SHA) and the head (usually the working tree or current branch). If the user did not say, find the merge base yourself with `git merge-base` and tell the user which base you used.
- the **task description**: the user's original request or the ticket, in the user's words.
- the path to the repo, and the **absolute path** of this skill's `references/review-checklist.md` (the subagent cannot resolve a relative skill path), with an instruction to read it and follow it. If the subagent cannot read that path, paste the checklist text into its prompt instead.

Do **not** give it your reasoning, your plan, your summary of what the change does, or your opinion on whether it is good. Those would contaminate the review. The reviewer works out what the code does by reading it.

### 2. Launch the subagent

Launch a new subagent (the Task tool). If the project has a `code-reviewer` subagent defined under `.claude/agents/`, use it. Otherwise use a general-purpose subagent and paste in the prompt from `assets/code-reviewer.md` as its instructions. The reviewer is read-only: it must not edit files, commit, or run anything that changes the repo.

Tell it to return its report in the format described in the checklist so that you can relay it faithfully.

### 3. Relay the result

Show the reviewer's report to the user **as written**. Do not soften findings, drop any, or add your own verdict. You may add a short note on what you would fix first, but only after the full report.

If the reviewer says it could not check something (for example it could not find the base ref, or the dependency audit needs network), pass that on too.

## Escalation of critical and high vulnerabilities

If the report contains any finding rated **critical** or **high**:

1. Put an alert **at the very top** of your reply, before the rest of the report, in this form:

   `SECURITY ALERT: <n> critical / <n> high finding(s) need human review before this goes any further`

   followed by, for each one: severity, file and line, one sentence on the impact, and the suggested fix.
2. **Stop.** Do not commit, push, merge, open or update a pull request, or declare the work done. Do not start fixing in the same turn unless the user tells you to.
3. If a notification tool is available in the session (for example a Slack or email connector), also use it to notify the human reviewer, and say that you did. If none is available, say so in one line instead of pretending to have notified anyone.
4. After fixes, run a **new** review with a **new** subagent. The same human who was alerted should confirm the fix is acceptable.

Medium and low findings go into the normal report and do not stop the work.

## After the review

- Verdict `BLOCK` (any critical or high finding, deleted or loosened tests without justification): do not proceed with commit or merge. Report and wait.
- Verdict `CHANGES REQUESTED` (medium issues, reuse problems, minor test weakening that needs a justification): report, and fix only if the user asks.
- Verdict `APPROVE`: say so, along with anything the reviewer could not check.

Never treat "the tests pass" as evidence that tests were not loosened. Passing tests are exactly what loosened tests produce.
