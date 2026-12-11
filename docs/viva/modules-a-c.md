# Viva preparation — modules A and C

Answer aloud first, then check. Open the file named and find the lines yourself: the examiner may ask you to show them.

## Module A (implemented)

**1. What happens at sign-in?**
`AuthService`: find the user by email, `CheckPasswordSignInAsync` with lockout, read the roles, create a JWT with them. 5 wrong passwords lock the account for 15 minutes (`DependencyInjection.AddRpmsIdentity`).

**2. How does the API know the caller on the next request?**
The `Authorization: Bearer` header. The JWT middleware in `Program.cs` checks issuer, audience, signature and lifetime; `ICurrentUser` reads the claims. No server session, no refresh token.

**3. What is the difference between 401 and 403, and where is each decided?**
401: no valid token (JWT middleware). 403: the role policy (`Policies.cs`) or the record check (`IRecordAccessService`, called by the service).

**4. Walk through submitting a proposal.**
`ProposalService.SubmitAsync`: exactly one PI (BR-02) → the caller is that PI → status DRAFT or REVISION_REQUIRED → first submission inside the call window (BR-04) → the PI holds `ROLE_PI` → requested budget equals the items and is within `max_budget` (BR-03) → on resubmission `round_no + 1` → status and history saved by one `SaveChangesAsync`.

**5. Why is resubmission allowed after the close date?**
BR-04 (2): the window applies to the first submission only; a revision is the committee's request.

**6. How is "one PI only" guaranteed if two requests arrive together?**
The filtered unique index `UX_Proposal_Member_SinglePi` (`is_pi = 1`). "Exactly one" and the role are checked in the service.

**7. Validate an XML file: what happens, in order?**
`ProposalXml.Read` validates against the embedded XSD and collects all errors and warnings with line and column → 400. Then `ImportXmlAsync`: milestone months, content rules, call published and open, budget totals, investigators exist, caller is the PI of the file or the Research Office → one transaction.

**8. Why report schema warnings as errors?**
A wrong root element or namespace only raises a warning, so the document would otherwise pass unchecked.

**9. How is XXE prevented?**
`DtdProcessing.Prohibit` and `XmlResolver = null` on the readers and the schema set.

**10. Why validate again on export?**
Stored data that breaks the schema is a server fault: 500 and a log entry rather than a wrong file.

**11. How is the status history permission decided?**
`HistoryService` reads the source record through its own service first, so the same 404 and 403 apply. A caller who may not see a reviewer's name does not get the actor of a review's history either.

**12. Explain a relationship.**
Proposal N:M Researcher through `Proposal_Member` (with `is_pi`); Call 1:N Criterion; Proposal 1:0..1 Project.

## Module C (designed in the SRS, not implemented on 2026-12-11)

Say clearly that it is design if asked before it is built. Redo this part against the code once it exists.

**1. Expense life cycle?**
By a member: PENDING_PI → PENDING_RO (PI confirms) → APPROVED or REJECTED. By the PI: starts at PENDING_RO.

**2. When is the budget checked?**
When the office approves: approved total of the line + this expense ≤ planned amount (BR-03 (5)) → 422 `ERR_BUDGET_EXCEEDED`. When the PI edits the budget: total ≤ approved budget and each line ≥ already spent.

**3. Who may not approve an expense?**
A Research Office user who is a member of that project (403).

**4. Why `rowversion` on Expense?**
Two people acting on the same expense: the second gets 409.

**5. Milestone rules?**
Due date within the project dates; once COMPLETED the percentage cannot drop, the date cannot change and it cannot be deleted; "overdue" is computed, never stored.

**6. Where are deliverable files?**
In a private Blob container; download through a read-only SAS link valid 10 minutes. Maximum 20 MB.

**7. Recompute a report figure.**
Budget Utilisation = approved expenses / planned budget × 100 over ACTIVE, EVALUATED and CLOSED projects. With the two seeded projects: 34,644,000 / 683,000,000 = 5.07 % ([e2e-01](../demo/e2e-01.md)). A zero denominator returns `null`.

**8. Why aggregate in SQL?**
Only the totals travel; loading rows into memory does not scale.

**9. How is the system deployed?**
API on App Service with settings holding the secrets, Azure SQL, Blob storage; WPF published self-contained and released on GitHub, pointing to the Azure URL.

## Questions about AI

Be ready to explain one correction from your own module in detail (for example the quota race: two requests both count 0 open reviews, both insert; fixed by locking the reviewer rows inside the transaction).
