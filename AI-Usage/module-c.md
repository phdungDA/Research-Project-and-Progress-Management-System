# AI usage — module C

Raw material for the files of SRS 10.2, which cover the whole team. Written by the AI tool from its own work session; **the member must check the row, fill the "Member's assessment" column and correct anything wrong.**

## Tool

Claude Code (Anthropic), used on the repository for module C.

## Usage register

| ID | Purpose | Output | Verification | Commit | Member's assessment |
|---|---|---|---|---|---|
| AI-C01 | Expenses API (days 6–8): 5 endpoints and `RejectPendingExpensesAsync` | code, tests, Postman requests, SRS 7.2 and PLAN.md updates | `dotnet build`, `dotnet test`, Newman run against a temporary local database; not yet reviewed by a member | `e6bcc65` | TODO |
| AI-C02 | Deliverables API (days 6-8): 5 endpoints, file storage (local and Azure Blob) | code, tests, Postman requests, README, SRS 7.2 and PLAN.md updates | `dotnet build`, `dotnet test`, Newman run with Azurite and a temporary local database; not yet reviewed by a member; not tried against a real Azure account | TODO | TODO |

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

## What was kept, changed or rejected

**TODO:** the member records this after reviewing the code.
