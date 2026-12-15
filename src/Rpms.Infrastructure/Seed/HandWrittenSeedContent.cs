using Rpms.Domain.Enums;

namespace Rpms.Infrastructure.Seed;

/// <summary>
/// ⚠ TEAM MEMBERS ONLY — never fill these values with AI (SRS 10.2, AGENTS.md section 14).
///
/// A proposal below is loaded only when every one of its values is written; the others are skipped with a warning.
/// Fill them in and restart the API: the proposals that are now complete are added.
///
/// Scores: one per criterion, in this order: Scientific merit (0–10), Feasibility (0–10), Budget (0–5),
/// written as a list of 3 numbers. Recommendation: Recommendation.Fund / Revise / Reject (add "using Rpms.Domain.Enums;").
/// ApprovedBudget (VND, APPROVED proposals only): more than 0 and at most the requested budget; otherwise leave null.
/// Evaluation score: 0–100.
/// </summary>
public static class HandWrittenSeedContent
{
    public static SeedContent Value { get; } = new(new Dictionary<int, SeedProposalContent>
    {
        // 1. APPROVED, ACTIVE project (CALL-2026-01): "Deep learning for quality inspection of printed circuit boards",
        // 18 months, requested 450,000,000.
        [1] = new(Final: new(
            FirstReview: new(Scores: [7, 8, 5], Comments: "Đề tài có sự chuẩn bị tốt, nội dung rõ ràng, tuy nhiên cần cải thiện thêm về mặt học thuật", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [9, 6, 4], Comments: "Đề tài có sự chuẩn bị tốt về phần kỹ thuật, tính ứng dụng cần được làm rõ hơn, chi phí rõ ràng", Recommendation: Recommendation.Revise),
            Decision: new(ApprovedBudget: 413000000, Rationale: "Hội đồng thống nhất phê duyệt do giải pháp kỹ thuật khả thi, yêu cầu nhóm nghiên cứu bổ sung chỉ tiêu đánh giá ứng dụng thực tế và điều chỉnh nhẹ dự toán"))),

        // 2. APPROVED, ACTIVE project (CALL-2026-01): "Low-cost sensor network for campus air quality monitoring",
        // 12 months, requested 300,000,000.
        [2] = new(Final: new(
            FirstReview: new(Scores: [10, 9, 5], Comments: "Đề tài tốt, sẽ được ứng dụng trong tương lai, chi phí hợp lý", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [8, 7, 3], Comments: "Đề tài có sự chuẩn bị kĩ lưỡng, tuy nhiên cần xem lại về chi phí", Recommendation: Recommendation.Reject),
            Decision: new(ApprovedBudget: 270000000, Rationale: "Dù phản biện 2 băn khoăn về chi phí, hội đồng đánh giá đề tài có tiềm năng ứng dụng cao trong khuôn viên trường nên phê duyệt kèm điều chỉnh giảm 10% kinh phí thiết bị"))),

        // 3. APPROVED, ACTIVE project: "Early screening of diabetic retinopathy from fundus images",
        // 24 months, requested 420,000,000.
        [3] = new(Final: new(
            FirstReview: new(Scores: [9, 9, 4], Comments: "Hướng nghiên cứu có ý nghĩa y tế cao, bộ dữ liệu thu thập tại bệnh viện tuyến tỉnh rất giá trị", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [8, 8, 5], Comments: "Phương pháp học sâu phù hợp, cần bổ sung cam kết bảo mật dữ liệu bệnh nhân và đạo đức nghiên cứu", Recommendation: Recommendation.Fund),
            Decision: new(ApprovedBudget: 400000000, Rationale: "Đề tài có tính nhân văn và khả năng chuyển giao lâm sàng cao, điều chỉnh nhẹ kinh phí mua sắm thiết bị"))),

        // 4. APPROVED, ACTIVE project: "Solar-powered drip irrigation for dragon fruit farms",
        // 24 months, requested 360,000,000.
        [4] = new(Final: new(
            FirstReview: new(Scores: [8, 9, 5], Comments: "Giải pháp thiết thực cho vùng trồng thanh long khô hạn, dự toán vật tư và tấm pin năng lượng mặt trời hợp lý", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [7, 8, 4], Comments: "Tính mới về mặt khoa học ở mức khá nhưng hiệu quả kinh tế - xã hội rõ rệt, nên ưu tiên triển khai", Recommendation: Recommendation.Fund),
            Decision: new(ApprovedBudget: 350000000, Rationale: "Phù hợp định hướng nông nghiệp bền vững và thích ứng biến đổi khí hậu"))),

        // 5. APPROVED in round 2, ACTIVE project: "Digital skills of small household businesses in the Mekong Delta",
        // 24 months, requested 240,000,000. "Earlier" is round 1, which ended with REVISION_REQUIRED.
        [5] = new(
            Final: new(
                FirstReview: new(Scores: [8, 8, 5], Comments: "Nhóm nghiên cứu đã bổ sung khung khảo sát định lượng và mở rộng mẫu tại 4 tỉnh ĐBSCL rất thuyết phục", Recommendation: Recommendation.Fund),
                SecondReview: new(Scores: [9, 8, 4], Comments: "Thuyết minh chỉnh sửa nghiêm túc, phương pháp phân tích dữ liệu rõ ràng, kinh phí phù hợp", Recommendation: Recommendation.Fund),
                Decision: new(ApprovedBudget: 230000000, Rationale: "Đáp ứng đầy đủ yêu cầu chỉnh sửa sau vòng 1, kết quả có giá trị tham mưu chính sách địa phương")),
            Earlier: new(
                FirstReview: new(Scores: [6, 7, 3], Comments: "Chủ đề cấp thiết nhưng cỡ mẫu khảo sát còn nhỏ, thiếu tiêu chí đo lường mức độ chuyển đổi số cụ thể", Recommendation: Recommendation.Revise),
                SecondReview: new(Scores: [5, 6, 4], Comments: "Cần làm rõ phương pháp chọn mẫu phân tầng và giảm bớt chi phí hội thảo không cần thiết", Recommendation: Recommendation.Revise),
                Decision: new(ApprovedBudget: null, Rationale: "Yêu cầu bổ sung khung lý thuyết đánh giá kỹ năng số và điều chỉnh lại dự toán khảo sát thực địa"))),

        // 6. APPROVED, ACTIVE project: "Digitising Han-Nom inscriptions of village communal houses",
        // 24 months, requested 270,000,000.
        [6] = new(Final: new(
            FirstReview: new(Scores: [9, 8, 5], Comments: "Đề tài cấp bách nhằm bảo tồn di sản văn hóa đang xuống cấp, quy trình rập thác bản và số hóa bài bản", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [8, 9, 4], Comments: "Nhóm nghiên cứu có chuyên môn Hán Nôm vững vàng, sản phẩm cơ sở dữ liệu mở rất hữu ích", Recommendation: Recommendation.Fund),
            Decision: new(ApprovedBudget: 265000000, Rationale: "Giá trị bảo tồn văn hóa cao, nhóm thực hiện có năng lực chuyên môn phù hợp"))),

        // 7. APPROVED, EVALUATED project: "Vibration-based fault diagnosis for induction motors",
        // 12 months, requested 390,000,000. (Evaluation metrics below are sample/demo data)
        [7] = new(
            Final: new(
                FirstReview: new(Scores: [8, 8, 4], Comments: "Mô hình chẩn đoán lỗi dựa trên phổ rung động có độ tin cậy cao, áp dụng tốt cho dây chuyền sản xuất", Recommendation: Recommendation.Fund),
                SecondReview: new(Scores: [9, 7, 4], Comments: "Kế hoạch thực nghiệm trên bệ thử động cơ rõ ràng, cần lưu ý tiến độ nhập cảm biến gia tốc", Recommendation: Recommendation.Fund),
                Decision: new(ApprovedBudget: 375000000, Rationale: "Tính khả thi cao, giải quyết bài toán bảo trì dự đoán thực tế trong công nghiệp")),
            Evaluation: new(Score: 88, Comments: "Hoàn thành đúng tiến độ và đầy đủ các sản phẩm đăng ký, thuật toán nhận diện lỗi vòng bi đạt độ chính xác trên 94%, đã công bố 01 bài báo quốc tế uy tín")),

        // 8. APPROVED, CLOSED project: "Adsorption of dyes from textile wastewater with rice husk biochar",
        // 12 months, requested 310,000,000. (Evaluation metrics below are sample/demo data)
        [8] = new(
            Final: new(
                FirstReview: new(Scores: [8, 9, 5], Comments: "Tận dụng phụ phẩm trấu để xử lý nước thải dệt nhuộm là hướng đi kinh tế tuần hoàn rất tốt, chi phí thấp", Recommendation: Recommendation.Fund),
                SecondReview: new(Scores: [7, 8, 5], Comments: "Quy trình nhiệt phân và biến tính than sinh học rõ ràng, cần bổ sung đánh giá khả năng tái sử dụng vật liệu", Recommendation: Recommendation.Fund),
                Decision: new(ApprovedBudget: 300000000, Rationale: "Đề tài thân thiện môi trường, tận dụng nguồn nguyên liệu sẵn có tại địa phương")),
            Evaluation: new(Score: 91, Comments: "Nghiệm thu đạt loại Xuất sắc, vật liệu than sinh học từ trấu cho hiệu suất hấp phụ màu đạt 92%, đã hoàn tất bàn giao quy trình và thanh quyết toán đúng quy định")),

        // 9. APPROVED, CANCELLED project: "Commuting behaviour of students and the use of public transport",
        // 24 months, requested 220,000,000. (Cancellation reason belongs to Project.CancelReason, e.g. PI changed institution)
        [9] = new(Final: new(
            FirstReview: new(Scores: [8, 7, 4], Comments: "Đề tài có ý nghĩa trong quy hoạch giao thông đô thị và giảm ùn tắc khu vực các trường đại học", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [7, 8, 4], Comments: "Bảng hỏi khảo sát thiết kế hợp lý, dự toán kinh phí phù hợp với quy mô nghiên cứu xã hội học", Recommendation: Recommendation.Fund),
            Decision: new(ApprovedBudget: 205000000, Rationale: "Đề tài có tính ứng dụng thực tiễn cao cho công tác quy hoạch giao thông công cộng, điều chỉnh giảm nhẹ chi phí in ấn và khảo sát"))),

        // 10. REJECTED: "Wearable monitoring of heart rate variability for shift workers",
        // 18 months, requested 350,000,000.
        [10] = new(Final: new(
            FirstReview: new(Scores: [5, 4, 3], Comments: "Tính mới hạn chế, các thiết bị đeo thương mại hiện nay đã đo biến thiên nhịp tim khá tốt", Recommendation: Recommendation.Reject),
            SecondReview: new(Scores: [4, 5, 2], Comments: "Dự toán mua sắm linh kiện và gia công phần cứng quá cao so với mục tiêu nghiên cứu, thiếu phương án xử lý nhiễu vận động", Recommendation: Recommendation.Reject),
            Decision: new(ApprovedBudget: null, Rationale: "Không phê duyệt do trùng lặp với các giải pháp thương mại sẵn có và hiệu quả đầu tư kinh phí chưa thuyết phục"))),

        // 11. REJECTED: "Biological control of fall armyworm in maize", 18 months, requested 280,000,000.
        [11] = new(Final: new(
            FirstReview: new(Scores: [5, 5, 3], Comments: "Quy trình nhân nuôi thiên địch ngoài đồng ruộng chưa được thiết kế chặt chẽ, rủi ro thất bại cao theo mùa vụ", Recommendation: Recommendation.Revise),
            SecondReview: new(Scores: [4, 4, 3], Comments: "Nhóm nghiên cứu chưa có kinh nghiệm công bố trong lĩnh vực phòng trừ sinh học, thiếu cơ sở vật chất phòng thí nghiệm đạt chuẩn", Recommendation: Recommendation.Reject),
            Decision: new(ApprovedBudget: null, Rationale: "Chưa đủ điều kiện cơ sở vật chất và tính khả thi thực nghiệm để triển khai trong giai đoạn hiện nay"))),

        // 12. REVISION_REQUIRED: "Oral histories of traditional craft villages", 12 months, requested 180,000,000.
        [12] = new(Final: new(
            FirstReview: new(Scores: [7, 7, 4], Comments: "Chủ đề giàu giá trị nhân văn, tuy nhiên cần xác định rõ phạm vi 2-3 làng nghề trọng điểm thay vì dàn trải", Recommendation: Recommendation.Revise),
            SecondReview: new(Scores: [6, 7, 3], Comments: "Cần bổ sung quy chuẩn lưu trữ tư liệu âm thanh/video và điều chỉnh lại định mức chi thù lao phỏng vấn nghệ nhân", Recommendation: Recommendation.Revise),
            Decision: new(ApprovedBudget: null, Rationale: "Yêu cầu chủ nhiệm đề tài thu hẹp phạm vi khảo sát, chuẩn hóa phương pháp phỏng vấn lịch sử truyền miệng và nộp lại thuyết minh chỉnh sửa"))),
    });
}