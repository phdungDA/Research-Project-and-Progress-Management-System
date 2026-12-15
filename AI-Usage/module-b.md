# AI usage — module B (Minh)

Raw material for the files of SRS 10.2, which cover the whole team.

## Tool

Claude Code (Anthropic), used on the repository for module B.

## Prompts (as written by the member, in Vietnamese)

Prompt set of Minh (member B), one prompt per phase of PLAN.md, each followed by a quick-check prompt. The prompts follow the SRS V4.2 names (BR, TC, SCR, error codes) and the task list of member B in PLAN.md.

**Scope of member B.** Modules: Organisations, Researchers, Reviews, Decisions, Projects (create, final evaluation, close, cancel) + `DbInitializer` (Seed Data). 23 endpoints, screens SCR-04 and SCR-05. Rules: BR-01, BR-03 (2)(3), BR-04 (3), BR-05, BR-07, BR-08, BR-09. Test cases: TC-07, TC-08, TC-09, TC-10, TC-11, TC-14, TC-20, TC-23, TC-25, TC-26.

**Common rules, repeated at the start of every prompt:**

> Đọc `AGENTS.md` và `PLAN.md` (phần B) trước. Chỉ sửa file thuộc module của B và `DbInitializer`; nếu cần đổi file dùng chung (`RpmsDbContext`, `Program.cs`, enum, `ErrorCodes.cs`, authorization handler, `IStatusHistoryService`) hoặc module khác thì dừng lại và ghi chính xác thay đổi cần gửi cho chủ module (migration chỉ do Dũng tạo). Dùng đúng tên trong SRS (trạng thái, `ERR_…`, BR, SCR, TC). Nếu code phải khác SRS thì cập nhật `docs/SRS.md` trong cùng PR. Không dùng AI để viết điểm review, nhận xét review hay lý do quyết định (SRS 10.2, AGENTS.md mục 14): để Minh tự điền. Commit, comment và tài liệu viết bằng tiếng Anh.

### Phase 1 (days 1–2): entities, `faculty_root` and minimal Seed Data

Prompt 1 — review the data layer and write `faculty_root`:

> Đọc `docs/SRS.md` mục 5.1, 5.2, 5.3, 6.2 BR-01 và 10.2.
> 1. Đối chiếu 9 entity của B (`Organisation`, `Researcher`, `Reviewer`, `Review`, `Review_Score`, `COI_Declaration`, `Decision`, `Project`, `Final_Evaluation`) và cấu hình EF của chúng với SRS 5.1/5.2 (cột, khoá, `UNIQUE`, `CHECK`, `DECIMAL`, `DeleteBehavior`). Nếu sai, không tự sửa mà liệt kê đoạn cấu hình EF cần đổi để gửi Dũng (A).
> 2. Viết hàm tính `faculty_root` của một đơn vị cho BR-01 (đơn vị `EXTERNAL` so sánh trực tiếp `org_id`).
> 3. Viết Minimal Seed Data trong `DbInitializer` (gộp trước Gate 1, cuối ngày 2): mỗi role một tài khoản, 5 đơn vị, 1 Call `PUBLISHED` có tiêu chí và hội đồng, 2 Project `ACTIVE` có milestone và ngân sách, để B và C test endpoint từ ngày 3.

Quick check after phase 1:

> 1. Liệt kê chỗ trong cấu hình EF của module B gọi `.HasColumnName()` thừa (vì `RpmsDbContext` đã tự chuyển snake_case) hoặc khác `DeleteBehavior.Restrict` ngoài danh sách cascade của SRS.
> 2. Viết unit test cho `faculty_root` với 3 trường hợp: đơn vị gốc, đơn vị con nhiều cấp, đơn vị `EXTERNAL`.

### Phase 2 (days 3–5): master data and peer review (16 endpoints)

Prompt 2 — master data and peer review API:

> Đọc `AGENTS.md` mục 5–9 và `docs/SRS.md` mục 2.2, 4.4, 6.2 (BR-01, BR-07, BR-08), 6.3, 7.2, 9.2 (TC-07, TC-08, TC-20, TC-23, TC-26).
> Làm theo thứ tự của mục 5 trong AGENTS.md (DTO → validator → service → controller → test) cho 16 endpoint:
> - Organisations: `GET`, `POST`, `PUT /{id}`. Researchers: `GET`, `GET /{id}`, `POST`, `PUT /{id}`. Reviewers: `GET`, `POST`.
> - `POST /proposals/{id}/reviewers`: lần đầu của mỗi vòng gửi danh sách ≥ 2 Reviewer; kiểm tra BR-01 (cùng thành viên, cùng `faculty_root` với PI tại thời điểm gán, hoặc có `COI_Declaration` ở bất kỳ vòng nào) và BR-07 (quota, kể cả khi nhiều request đồng thời); một người lỗi thì từ chối cả danh sách (422 `ERR_REVIEWER_COI_DETECTED` / `ERR_MIN_REVIEWERS` / `ERR_REVIEWER_QUOTA`); tạo các Review, chuyển Proposal sang `UNDER_REVIEW` và ghi `IStatusHistoryService` trong cùng một transaction.
> - `GET /reviews`, `GET /reviews/{id}` (Reviewer chỉ xem bài của mình, người khác nhận 403 `ERR_FORBIDDEN_RESOURCE`), `POST /reviews/{id}/accept` (đặt `coi_confirmed_at`), `PUT /reviews/{id}/scores` và `POST /reviews/{id}/submit` (chỉ khi đã xác nhận COI, tính `total_score` theo SRS 6.3), `POST /reviews/{id}/decline` (lý do COI thì tạo `COI_Declaration`).
> Dùng `record` DTO, FluentValidation, `AsNoTracking()` + `Select`, `TimeProvider`, `ICurrentUser`, `IRecordAccessService`, hằng số trong `ErrorCodes`. Mỗi BR có một test hợp lệ và một test vi phạm.

Quick check after phase 2:

> 1. Tìm lỗ hổng cho phép Reviewer xem toàn bộ nội dung Proposal, lưu điểm hoặc nộp bài trước khi `coi_confirmed_at` có giá trị (phải chặn 409 `ERR_COI_NOT_CONFIRMED`), và chỗ nào để lộ danh tính Reviewer cho thành viên đề tài.
> 2. Viết integration test rollback: `POST /proposals/{id}/reviewers` với 3 Reviewer mà người thứ 3 vi phạm BR-01 (cùng `faculty_root` hoặc từng khai báo COI) → 422, không có `Review` nào được tạo và Proposal giữ nguyên `SUBMITTED`, không có dòng history mới.

### Phase 3 (days 6–8): decisions, project creation and SCR-04

Prompt 3 — decisions, project and WPF SCR-04:

> Đọc `AGENTS.md` mục 6, 8, 9, 11 và `docs/SRS.md` mục 2.2, 4.4, 5.2, 6.2 (BR-03 (2)(3), BR-04 (3), BR-05, BR-08), 7.2, 9.2 (TC-09, TC-10, TC-11).
> 1. `GET /proposals/{id}/decisions` (điểm từng review và điểm trung bình của vòng) và `POST /proposals/{id}/decisions`: chỉ thành viên `ROLE_COM` trong hội đồng của Call và không là thành viên Proposal (BR-05, 403 `ERR_COMMITTEE_UNAUTHORIZED`); vòng hiện tại có ≥ 2 review `SUBMITTED` và không còn review `ASSIGNED` (BR-08, 422 `ERR_REVIEWS_INCOMPLETE`).
> 2. Quyết định `APPROVED` chạy trong **một** transaction: yêu cầu `approvedBudget ≤ requestedBudget` (BR-03 (2)) và `startDate`; `end_date = start_date + duration_months tháng − 1 ngày` (BR-04 (3)); tạo `Project`; sao chép Milestone theo `target_month`; chia lại các dòng ngân sách = dòng đề xuất × approved / requested, làm tròn xuống 1.000 VND, phần dư cộng vào dòng lớn nhất để tổng đúng bằng `approved_budget` (BR-03 (3)); ghi history cho Proposal và Project.
> 3. `GET /projects`, `GET /projects/{id}` lọc theo phạm vi của người gọi (SRS 4.4).
> 4. WPF `SCR-04` (Reviewer assignment & Peer review): `CommunityToolkit.Mvvm`, `INotifyDataErrorInfo`, gọi qua `ApiClient`, hiện lỗi `ProblemDetails`, menu và nút theo role từ `GET /auth/me`; code-behind chỉ chứa code giao diện.

Quick check after phase 3:

> 1. Viết test thuật toán chia ngân sách: ví dụ TC-11 (requested 450.000.000, approved 420.000.000, startDate 2026-06-01, duration 18 → `end_date` 2027-11-30) và một ví dụ lẻ (requested 100.000.000, approved 73.333.000, 3 dòng): từng dòng chia hết cho 1.000 và tổng đúng bằng `approved_budget`.
> 2. Viết test rollback: nếu bước tạo Project, Milestone hoặc Budget lỗi thì không có Decision và không đổi trạng thái Proposal.
> 3. Kiểm tra `SCR-04`: code-behind không chứa business logic; nút hiện/ẩn đúng theo role.

### Phase 4 (days 9–10): final evaluation, close/cancel, full Seed Data, SCR-05 and tests

Prompt 4 — finish module B before Gate 2:

> Đọc `AGENTS.md` mục 8, 9, 11, 14, 15 và `docs/SRS.md` mục 2.2, 5.3, 6.2 (BR-05, BR-09), 7.2, 9.2.
> 1. `POST /projects/{id}/evaluation` (BR-05; BR-09: mọi Milestone `COMPLETED`, mọi Deliverable bắt buộc `VERIFIED`, không còn Expense `PENDING_PI`/`PENDING_RO`, thông báo nêu số lượng còn thiếu; 422 `ERR_PROJECT_NOT_READY`; điểm xếp loại tự tính), `PATCH /projects/{id}/close` và `PATCH /projects/{id}/cancel` đúng bảng chuyển trạng thái SRS 2.2. Huỷ project chạy trong một transaction: đổi sang `CANCELLED`, ghi history, gọi `RejectPendingExpenses(projectId)` của Trường (C) — chỉ gọi, không sửa code của C.
> 2. WPF `SCR-05` (Committee: Decisions & Final evaluation): bảng điểm theo review và trung bình, form quyết định có xem trước ngân sách chia tỷ lệ (làm tròn 1.000 VND) trước khi gửi, chấm điểm đánh giá cuối cho project đủ điều kiện.
> 3. Seed Data đầy đủ theo SRS 5.3 và `docs/seed-data.md` trong `DbInitializer` (gộp trước cuối ngày 9; Dũng đóng góp Call/Proposal, Trường đóng góp Milestone/Expense) để Dashboard có số liệu cho cả 7 KPI. Chỉ viết code nạp dữ liệu; điểm, nhận xét, khuyến nghị và lý do quyết định trong `HandWrittenSeedContent.cs` do Minh viết tay.
> 4. Viết xUnit cho TC-07, TC-08, TC-09, TC-10, TC-11, TC-14, TC-20, TC-23, TC-25, TC-26 (mỗi BR có một case hợp lệ và một case vi phạm) và thêm request cho các endpoint của B vào `tests/Rpms.Tests/api/RPMS.master-data-peer-review.postman_collection.json` và `RPMS.postman_collection.json` (có assertion, theo thứ tự luồng nghiệp vụ).

Quick check after phase 4:

> 1. Mỗi dòng của module B trong ma trận SRS 4.4 có ít nhất một test trả 403 chưa (đặc biệt: thành viên đề tài cố ý ra Decision hoặc chấm Review/đánh giá cuối cho đề tài của mình)? `PolicyMatrixTests` còn khớp với `Policies.cs`?
> 2. Mọi chỗ chuyển trạng thái trong `Reviews`, `Decisions`, `Projects` có gọi `IStatusHistoryService.Record(...)` trước cùng `SaveChangesAsync()` chưa?
> 3. Nạp Seed Data thật (giá trị viết tay) vào một database tạm, đăng nhập bằng tài khoản Research Office và kiểm tra cả 7 KPI cùng drill-down có số liệu; sau đó xoá database tạm.
> 4. Chạy `dotnet build RPMS.slnx` và `dotnet test RPMS.slnx`, báo cáo warning hoặc test lỗi nếu có.

### Phase 5 (days 11–14): acceptance on Azure, E2E-01, SRS sync and viva

Prompt 5 — acceptance tests and submission:

> Đọc `AGENTS.md` mục 1, 14, 15 và `PLAN.md` (Days 11–14 và Submission checklist).
> 1. Bổ sung integration test 401, 403 và rollback cho module B để Dũng (A) gộp vào bộ test chung.
> 2. Đối chiếu 23 endpoint của B (đường dẫn, HTTP status, `errorCode`) và các bảng của B với `docs/SRS.md`; liệt kê điểm lệch cần sửa SRS (bản Word do cả nhóm cập nhật theo).
> 3. Kiểm tra không lộ secret hoặc mật khẩu trong code, file cấu hình, seed và tài liệu; ghi vào `AI-Usage/module-b.md` các trường hợp thật mà đầu ra của AI đã bị sửa hoặc từ chối (cả nhóm cần ≥ 3), không bịa.
> 4. Khi Azure đã chạy (Trường deploy): lập kịch bản chạy luồng 9 bước trên bản deploy, ghi lỗi thành Issue; chuẩn bị dữ liệu demo cho E2E-01 (WPF bản Release gọi API trên Azure, RO duyệt một khoản chi của project `ACTIVE`).
> 5. Bản nháp báo cáo cuối, slide và kịch bản video demo cho phần của B (để Minh chỉnh sửa và tự quay/trình bày).

Quick check before the PR and the viva:

> 1. Đối chiếu `git diff` của nhánh với Definition of Done (AGENTS.md mục 15) và viết mô tả PR vào `develop`: endpoint, BR, SCR, TC liên quan, có migration hay không (nếu không thì ghi rõ), các mục SRS đã đổi.
> 2. Đặt 10 câu vấn đáp khó nhất về chỗ module B giao tiếp với module A (Proposals, History, `IStatusHistoryService`, Authorization Handlers) và module C (Milestones, Budgets, `RejectPendingExpenses`, 7 KPI), kèm câu trả lời ngắn dựa trên code hiện tại.
