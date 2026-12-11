# AI usage — module B (Minh)

Raw material for the files of SRS 10.2, which cover the whole team. Written by the AI tool from its own work session; **Minh must check each row, fill the "Member's assessment" column and correct anything wrong.**

## Tool

Claude Code (Anthropic), used on the repository for module B.

## Usage register

| ID | Purpose | Output | Verification | Commit | Member's assessment |
|---|---|---|---|---|---|
| AI-B01 | master data, peer review, decisions, project queries, minimal Seed Data (days 1–8) | code and tests | tests; member's review found 4 defects (AI-B02) | `f3e8a74` … `394b7d0` | TODO |
| AI-B02 | fix the 4 defects the member reported | code and tests | tests failing before the fix, passing after | `6bf6eb9` | TODO |
| AI-B03 | final evaluation, close, cancel, full Seed Data (days 9–10) | code, tests, Postman requests | tests, Newman, local run | `b0aa453`, `70e6585` | TODO |
| AI-B04 | authorization, rollback and workflow tests; drafts of the report, slides, demo script and viva notes (days 11–14) | tests and documents | tests; documents not yet checked by a member | this branch | TODO |
| AI-B05 | WPF screens SCR-04 and SCR-05 | code and documents | build; temporary UI driver against a seeded throwaway database; not yet checked by a member | this branch | TODO |

## Prompts (as written by the member, in Vietnamese)

- AI-B02: the member described 4 defects (reviewer identity visible to a PI on the committee; conflict of interest checked against the unit stored on the proposal; quota exceeded by simultaneous assignments; account unlinked by `PUT /researchers/{id}`) and asked for them to be fixed.
- AI-B03: "Đọc kĩ agents.md và plan.md rồi làm phần của Minh ngày 9-10, ko làm ảnh hưởng đến code của người khác"
- AI-B04: "Đọc kĩ file agents.md và plan.md rồi làm nhiệm vụ của Minh ngày 11-14"

**TODO:** the prompt of AI-B01.

- AI-B05: "làm nốt những phần còn thiếu trong nhiệm vụ của Minh đi"

## Cases where AI output was corrected (real)

| Original output | Why it was wrong | Chosen correction | Verified by |
|---|---|---|---|
| the committee view of reviews ignored membership | broke blind review for a PI on the committee | members get no committee view | `A_proposal_member_on_the_committee_gets_no_committee_view` |
| COI compared `Proposal.OrgId` | the PI may have moved since | compare the PI's current unit (BR-01) | `Coi_uses_the_current_unit_of_the_pi` |
| quota counted before the transaction | simultaneous requests all passed | lock reviewer rows, then count | `Assignments_made_at_the_same_moment_cannot_exceed_max_quota` |
| `PUT /researchers/{id}` without `userId` unlinked the account | the PI lost their proposals | refuse while a proposal member | `The_account_of_a_proposal_member_cannot_be_unlinked` |
| seeded draft call could be dated in the future | wrong when loaded before 09:00 Vietnam time | date it the day before; test tightened | `DbInitializerTests` (found by the AI during a local run, not by a member) |

## Values written by people

The review scores, comments, recommendations, approved budgets and rationales of seed proposals 1 and 2 were supplied by the member (`c796084`). The AI copied them into the file without writing any of them.
