# AI usage — module C

Raw material for the files of SRS 10.2, which cover the whole team. Written by the AI tool from its own work session; **the member must check the row, fill the "Member's assessment" column and correct anything wrong.**

## Tool

Claude Code (Anthropic), used on the repository for module C.

## Usage register

| ID | Purpose | Output | Verification | Commit | Member's assessment |
|---|---|---|---|---|---|
| AI-C01 | Expenses API (days 6–8): 5 endpoints and `RejectPendingExpensesAsync` | code, tests, Postman requests, SRS 7.2 and PLAN.md updates | `dotnet build`, `dotnet test`, Newman run against a temporary local database; not yet reviewed by a member | `e6bcc65` | TODO |
| AI-C02 | Deliverables API (days 6-8): 5 endpoints, file storage (local and Azure Blob) | code, tests, Postman requests, README, SRS 7.2 and PLAN.md updates | `dotnet build`, `dotnet test`, Newman run with Azurite and a temporary local database; not yet reviewed by a member; not tried against a real Azure account | TODO | TODO |
| AI-C03 | WPF screens SCR-06 (Projects, Milestones & Deliverables) and SCR-07 (Budget & Expenses): `ApiClient` methods, ViewModels, views, menu wiring, new test project `Rpms.Wpf.Tests` | code, 29 tests (ApiClient, ViewModels, views opened in a WPF window), PLAN.md and AGENTS.md updates | `dotnet build`, `dotnet test`; both screens opened in a test window against a fake API; not run against the real API by a person; not yet reviewed by a member | TODO | TODO |
| AI-C04 | Reports API (days 9-10): `GET /reports/aggregate`, `/drilldown`, `/export` (json, xml, csv, pdf with QuestPDF) and WPF screen SCR-08 with LiveCharts2 (7 cards, summary table, 4 charts, click-to-drill-down, export) | code, 18 integration tests, 15 WPF tests, Postman requests (folder 09), SRS 8.1/8.3 notes and PLAN.md updates | `dotnet build`, `dotnet test`, Newman run of `RPMS.postman_collection.json` against a temporary LocalDB database (136 requests, 219 assertions, 0 failed), SCR-08 opened in a test window against a fake API; Context7 was unreachable, so the QuestPDF and LiveCharts2 APIs were checked by compiling only; not run against a real database by a person; not yet reviewed by a member | TODO | TODO |

## Prompts (as written by the member, in Vietnamese)

AI-C01: "Merge nhánh feature/milestones-budgets-api vào nhánh hiện tại, sau đó đọc và thực hiện toàn bộ yêu cầu trong file @task.txt". The file `task.txt` held:

> Hãy đọc kỹ AGENTS.md (mục 4, 5, 6, 7, 8, 9, 12, 15) và docs/SRS.md (mục 2.2 chuyển trạng thái Expense, 4.4 phân quyền, 5.1/5.2 bảng Expense và rowversion, 6.2 các luật BR-03(5), BR-04(5), BR-10(3), 7.1/7.2 JSON contract và endpoint catalogue, 9.2 các test case TC-13, TC-17, TC-18, TC-28).
>
> Thực hiện DUY NHẤT Phần 3 của Thành viên C trong PLAN.md (Days 6-8 — Expenses API):
> 1. Module Expenses (5 endpoints + 1 hàm nội bộ cho module B):
>    - GET /api/v1/projects/{id}/expenses (phân trang, lọc, sắp xếp trên SQL, kiểm tra quyền xem theo phạm vi dự án)
>    - POST /api/v1/projects/{id}/expenses (kiểm tra Project đang ACTIVE theo BR-10, kiểm tra expense_date hợp lệ theo BR-04(5), dòng ngân sách thuộc dự án; lưu ý quy tắc nghiệp vụ: nếu người tạo là PI của dự án thì trạng thái khởi tạo nhảy thẳng sang PENDING_RO, ngược lại bắt đầu ở PENDING_PI; ghi lịch sử trạng thái qua IStatusHistoryService trong cùng transaction)
>    - PATCH /api/v1/expenses/{id}/confirm (dành cho PI xác nhận khoản chi từ PENDING_PI -> PENDING_RO; kiểm tra quyền PI của dự án và ghi status history)
>    - PATCH /api/v1/expenses/{id}/approve (dành cho Research Office duyệt chi; kiểm tra BR-03(5): tổng các khoản đã duyệt + khoản mới <= planned_amount của dòng ngân sách tương ứng; tuân thủ tách bạch nhiệm vụ: RO không được duyệt chi cho dự án mà chính mình là thành viên; xử lý concurrency conflict với rowversion -> 409 ERR_CONCURRENCY_CONFLICT)
>    - PATCH /api/v1/expenses/{id}/reject (từ chối khoản chi kèm lý do, chuyển sang REJECTED và ghi status history)
>    - Tạo phương thức công khai trong service (ví dụ `RejectPendingExpensesAsync(int projectId, CancellationToken ct)`) để module B (của Minh) gọi khi hủy dự án (chuyển toàn bộ khoản chi đang PENDING_* sang REJECTED trong cùng transaction).
> 2. Tuân thủ nghiêm ngặt quy tắc repo:
>    - Không tự ý sửa file dùng chung (RpmsDbContext, ErrorCodes.cs, Policies.cs...) nếu không bắt buộc; báo cáo lại nếu thiếu hằng số nào.
>    - Bổ sung Unit/Integration tests đầy đủ cho các BR liên quan (bao gồm cả case hợp lệ, vi phạm ngân sách 422, xung đột thành viên 403, rowversion 409) và hoàn thiện các test case TC-13, TC-17, TC-18, TC-28.
>    - Bổ sung các request kèm assertions vào `tests/Rpms.Tests/api/RPMS.postman_collection.json`.
>    - Đánh dấu [x] các mục tương ứng của Expenses trong PLAN.md.
>    - Tuyệt đối KHÔNG làm sang Deliverables, Reports hay màn hình WPF ở bước này.
>
> Sau khi code xong:
> - Xóa file nháp task.txt (nếu có).
> - Chạy `dotnet build RPMS.slnx` và `dotnet test RPMS.slnx`, tự sửa mọi lỗi/warning cho đến khi pass 100%.
> - Tóm tắt các file đã tạo/sửa, các điểm lưu ý cho nhóm và gợi ý lệnh git commit + mô tả PR chuẩn.

AI-C02: "Tôi chưa có Azure Storage Account thật, hãy làm theo hướng tạo interface lưu trữ file (cài sẵn implementation chạy local/in-memory và chuẩn bị sẵn cấu trúc Azure Blob Storage để cắm connection string vào sau), đồng thời đọc và thực hiện toàn bộ yêu cầu trong file @task.txt." The file `task.txt` held:

> Hãy đọc kỹ AGENTS.md (mục 2, 4, 5, 6, 7, 8, 9, 12, 15) và docs/SRS.md (mục 2.2 chuyển trạng thái Deliverable, 4.4 phân quyền, 5.1/5.2 bảng Deliverable, 6.2 các luật liên quan BR-10, 7.1/7.2 JSON contract và endpoint catalogue, 9.2 các test case TC-21, TC-29, TC-30).
>
> Thực hiện DUY NHẤT Phần 4 của Thành viên C trong PLAN.md (Days 6-8 — Deliverables API):
> 1. Kiểm tra dịch vụ lưu trữ file (Azure Blob Storage) hiện có trong `Rpms.Infrastructure` xem A đã tạo sẵn interface/service gì chưa để tái sử dụng đúng chuẩn (tuyệt đối không tự ý sửa file dùng chung nếu không bắt buộc).
> 2. Xây dựng đầy đủ 5 endpoints của module Deliverables:
>    - `GET /api/v1/projects/{id}/deliverables` (lấy danh sách sản phẩm bàn giao của dự án, kiểm tra quyền truy cập dự án qua IRecordAccessService).
>    - `POST /api/v1/projects/{id}/deliverables` (nhận multipart/form-data upload file, lưu vào private container trên Azure Blob Storage, giới hạn dung lượng tối đa 20 MB, kiểm tra định dạng file theo SRS, kiểm tra Project phải đang ACTIVE theo BR-10, milestone thuộc dự án, ghi lịch sử trạng thái qua IStatusHistoryService trong cùng transaction).
>    - `PUT /api/v1/deliverables/{id}` (cho phép nộp lại file/thông tin mới khi Deliverable đang ở trạng thái REJECTED, kiểm tra Project ACTIVE và ghi status history).
>    - `GET /api/v1/deliverables/{id}/file` (tạo và trả về read-only SAS link từ Azure Blob có thời hạn hết hạn đúng 10 phút; kiểm tra quyền xem của người gọi).
>    - `PATCH /api/v1/deliverables/{id}/verify` (dành cho Research Office thẩm định: duyệt VERIFIED hoặc từ chối REJECTED kèm lý do bắt buộc; tuân thủ tách bạch nhiệm vụ — RO không được thẩm định cho dự án mà chính mình là thành viên; ghi status history).
> 3. Tuân thủ nghiêm ngặt quy tắc repo:
>    - Bổ sung Unit/Integration tests đầy đủ (cả case hợp lệ, vượt quá 20 MB, nộp lại sau REJECTED, RO tự duyệt dự án của mình trả về 403, kiểm tra SAS link) và hoàn thiện các test case TC-21, TC-29, TC-30.
>    - Bổ sung các request kèm assertions vào file Postman collection của module C.
>    - Đánh dấu `[x]` các mục tương ứng của Deliverables trong `PLAN.md` và cập nhật thêm nhật ký vào `AI-Usage/module-c.md`.
>    - Tuyệt đối KHÔNG làm sang màn hình WPF (SCR-06, SCR-07, SCR-08) hay Reports ở bước này.
>
> Sau khi code xong:
> - Xóa file nháp `task.txt`.
> - Chạy `dotnet build RPMS.slnx` và `dotnet test RPMS.slnx`, tự sửa mọi lỗi/warning cho đến khi pass 100%.
> - Tóm tắt các file đã tạo/sửa, điểm cần lưu ý cho nhóm và gợi ý lệnh git commit + tiêu đề/mô tả PR chuẩn.

AI-C03: "đọc và thực hiện toàn bộ yêu cầu trogn file @task" (the file is `task.txt`). It held:

> Hãy đọc kỹ AGENTS.md (mục 4, 6, 7, 8, 11, 12, 15) và docs/SRS.md (mục 4.4 phân quyền, 6.1 mô tả màn hình SCR-06 và SCR-07, 7.1/7.2 JSON contract của Projects, Milestones, Deliverables, Budgets và Expenses).
>
> Thực hiện DUY NHẤT Phần 5 của Thành viên C trong PLAN.md (Days 6-8 — Hai màn hình WPF SCR-06 và SCR-07):
> 1. Bổ sung đầy đủ các hàm gọi API của Projects, Milestones, Deliverables, Budgets và Expenses vào `ApiClient`.
> 2. Màn hình SCR-06: danh sách dự án (phân trang/lọc/sắp xếp từ server) + chi tiết; Milestones (thêm, sửa, khóa due_date khi COMPLETED, xóa, cập nhật %); Deliverables (chọn file ≤ 20MB PDF/DOCX/ZIP/CSV, upload/nộp lại, mở link SAS, Verify/Reject kèm lý do theo role).
> 3. Màn hình SCR-07: chọn dự án, bảng Budgets (PI chỉnh khi ACTIVE, tổng so với approved_budget), danh sách Expenses có phân trang/lọc, form tạo khoản chi, nút Confirm (PI), Approve / Reject kèm lý do (Research Office).
> 4. Validate bằng `INotifyDataErrorInfo`, hiển thị lỗi ProblemDetails/`errors[]`, gắn SCR-06/SCR-07 vào menu, đánh dấu `[x]` trong PLAN.md, cập nhật nhật ký AI-Usage; KHÔNG làm API Reports hay SCR-08.
>
> Sau khi code xong: xóa `task.txt`, chạy `dotnet build RPMS.slnx` và `dotnet test RPMS.slnx` cho đến khi pass, kiểm thử các ViewModel/ApiClient mới và khởi chạy thử `Rpms.Wpf`, tóm tắt file đã tạo/sửa và gợi ý lệnh git commit + mô tả PR.

AI-C04: "Đọc và thực hiện toàn bộ yêu cầu trong file @task.txt" (the file is `task.txt`). It held:

> Hãy đọc kỹ AGENTS.md (mục 2, 4, 5, 6, 7, 8, 9, 11, 12, 15) và docs/SRS.md (mục 4.4, 6.1 SCR-08, 7.1/7.2 Reports, 8.1/8.2, 9.2).
>
> Thực hiện DUY NHẤT Phần 6 của Thành viên C trong PLAN.md (Days 9-10 — Reports API và màn hình WPF SCR-08 Dashboard):
> 1. Kiểm tra các package đã cài (QuestPDF Community, LiveChartsCore.SkiaSharpView.WPF); thiếu thì cài đúng phiên bản tương thích .NET 10.
> 2. Reports API: `GET /reports/aggregate` (lọc ngày, đơn vị, đợt gọi, lĩnh vực; 7 KPI, bảng theo đơn vị, dữ liệu 4 biểu đồ, GROUP BY trên SQL, mẫu số 0 trả về null), `GET /reports/drilldown`, `GET /reports/export?format=json|xml|csv|pdf`.
> 3. WPF `SCR-08`: bộ lọc, nút tải lại và xuất (SaveFileDialog), 7 thẻ KPI, bảng theo đơn vị, biểu đồ LiveCharts2, click-to-drill-down, gắn vào menu.
> 4. Không sửa file dùng chung nếu không bắt buộc; test đầy đủ 3 endpoints (7 công thức, mẫu số 0, lọc, drilldown, 4 định dạng, 403) và ViewModel/ApiClient của SCR-08; Postman; đánh dấu `[x]` Days 9-10; thêm dòng AI-C04.
>
> Sau khi code xong: xóa `task.txt`, chạy `dotnet build RPMS.slnx` và `dotnet test RPMS.slnx` cho đến khi pass, tóm tắt file, điểm cần lưu ý và gợi ý tiêu đề/mô tả PR.

## What was kept, changed or rejected

**TODO:** the member records this after reviewing the code.
