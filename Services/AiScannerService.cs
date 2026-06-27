using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace BACKEND;

public enum AiScanType { INFO_CHECK, SELL_LISTING, LEGIT_CHECK }

// ── DTO nội bộ để deserialize JSON từ Gemini ──────────────────────────────
file class GeminiAiScanResult
{
    [JsonPropertyName("brand")]      public string? Brand { get; set; }
    [JsonPropertyName("material")]   public string? Material { get; set; }
    [JsonPropertyName("style")]      public string? Style { get; set; }
    [JsonPropertyName("estimatedPrice")] public string? EstimatedPrice { get; set; }
}

file class GeminiLegitResult
{
    [JsonPropertyName("brand")]     public string? Brand { get; set; }
    [JsonPropertyName("riskLevel")] public string? RiskLevel { get; set; }
    [JsonPropertyName("redFlags")]  public List<string>? RedFlags { get; set; }
    [JsonPropertyName("advice")]    public string? Advice { get; set; }
}

file class GeminiImageQualityResult
{
    [JsonPropertyName("passed")]        public bool Passed { get; set; }
    [JsonPropertyName("status")]        public string? Status { get; set; }
    [JsonPropertyName("passed_checks")] public List<string>? PassedChecks { get; set; }
    [JsonPropertyName("failed_checks")] public List<string>? FailedChecks { get; set; }
    [JsonPropertyName("advice")]        public string? Advice { get; set; }
}

file class GeminiAutoFillResult
{
    [JsonPropertyName("name")]                public string? Name { get; set; }
    [JsonPropertyName("brand")]               public string? Brand { get; set; }
    [JsonPropertyName("category")]            public string? Category { get; set; }
    [JsonPropertyName("style")]               public string? Style { get; set; }
    [JsonPropertyName("gender")]              public string? Gender { get; set; }
    [JsonPropertyName("description")]         public string? Description { get; set; }
    // Gemini đôi khi trả số, đôi khi trả chuỗi → dùng JsonElement để xử lý cả hai
    [JsonPropertyName("estimatedPrice")]      public JsonElement? EstimatedPrice { get; set; }
    [JsonPropertyName("material")]            public string? Material { get; set; }
    [JsonPropertyName("condition")]           public string? Condition { get; set; }
    [JsonPropertyName("conditionPercentage")] public JsonElement? ConditionPercentage { get; set; }
    [JsonPropertyName("defects")]             public List<string>? Defects { get; set; }
    [JsonPropertyName("color")]               public string? Color { get; set; }

    public string? GetEstimatedPrice() => EstimatedPrice switch
    {
        { ValueKind: JsonValueKind.Number } e => e.GetRawText(),
        { ValueKind: JsonValueKind.String } e => e.GetString(),
        _ => null
    };

    public int? GetConditionPercentage() => ConditionPercentage switch
    {
        { ValueKind: JsonValueKind.Number } e => e.TryGetInt32(out var v) ? v : null,
        { ValueKind: JsonValueKind.String } e => int.TryParse(e.GetString(), out var v) ? v : null,
        _ => null
    };
}

public class AiScannerService(IConfiguration config, AppDbContext db, ILogger<AiScannerService> logger)
{
    // Model nhanh: dùng cho INFO_CHECK (tra cứu & tìm kiếm)
    private const string ModelFlash = "gemini-3.1-flash-lite";

    // Model sâu: dùng cho SELL_LISTING (viết mô tả bán hàng)
    private const string ModelPro = "gemini-3.1-pro";

    private string ApiKey => config["Gemini:ApiKey"] ?? "";

    private static readonly Dictionary<string, string> SlotDescriptions = new()
    {
        ["front"] = "hình ảnh mặt trước của một sản phẩm thời trang (áo, quần, váy, túi xách, giày...). Bạn hãy dễ tính, chỉ cần có quần áo/phụ kiện thì trả lời YES",
        ["back"]  = "hình ảnh mặt sau của một sản phẩm thời trang (lưu ý: đối với một số loại áo, váy, mặt sau có thể trông rất giống mặt trước. Hãy dễ tính, nếu là quần áo thì cứ trả lời YES)",
        ["tag"]   = "hình ảnh có chứa mác thương hiệu, logo hoặc mác size của sản phẩm thời trang",
        ["opt1"]  = "bất kỳ hình ảnh nào có liên quan đến quần áo, giày dép, phụ kiện thời trang. Hãy dễ tính, cứ có quần áo là trả lời YES",
        ["opt2"]  = "bất kỳ hình ảnh nào có liên quan đến quần áo, giày dép, phụ kiện thời trang. Hãy dễ tính, cứ có quần áo là trả lời YES",
        ["opt3"]  = "bất kỳ hình ảnh nào có liên quan đến quần áo, giày dép, phụ kiện thời trang. Hãy dễ tính, cứ có quần áo là trả lời YES",
    };

    private static readonly Dictionary<string, string> SlotErrorMessages = new()
    {
        ["front"] = "Ảnh ô số 1 chưa đúng! Vui lòng chụp rõ mặt trước sản phẩm.",
        ["back"]  = "Ảnh ô số 2 chưa đúng! Vui lòng chụp mặt sau sản phẩm.",
        ["tag"]   = "Ảnh ô số 3 chưa đúng! Vui lòng chụp cận cảnh mác thương hiệu, logo hoặc size.",
        ["opt1"]  = "Ảnh phụ 1 chưa rõ ràng.",
        ["opt2"]  = "Ảnh phụ 2 chưa rõ ràng.",
        ["opt3"]  = "Ảnh phụ 3 chưa rõ ràng.",
    };

    // ── Scan ───────────────────────────────────────────────────────────────
    public async Task<AiScanResultResponse> ScanImage(IFormFileCollection files, AiScanType type)
    {
        EnsureApiKey();

        // Chọn model theo loại scan — giống BE_TWINL
        var modelId = type == AiScanType.INFO_CHECK ? ModelFlash : ModelPro;
        var temperature = type == AiScanType.INFO_CHECK ? 0.1 : 0.4;
        logger.LogInformation("AI Scan type={Type}, model={Model}", type, modelId);

        var prompt = type == AiScanType.INFO_CHECK
            ? "Đây là hình ảnh một món đồ thời trang (quần áo, giày dép, túi xách...). " +
              "Hãy phân tích và trả về CHÍNH XÁC định dạng JSON sau (không chứa markdown, chỉ trả về chuỗi JSON thô): " +
              "{\"brand\": \"tên thương hiệu nếu có, hoặc 'Không xác định'\", " +
              "\"material\": \"chất liệu chính\", " +
              "\"style\": \"phong cách hoặc kiểu dáng\", " +
              "\"estimatedPrice\": \"giá bán lẻ ước tính tiền Việt Nam, dạng chuỗi (VD: '~ 300.000 VNĐ')\"}"
            : "Đây là hình ảnh một món đồ thời trang secondhand. " +
              "Hãy phân tích kỹ lưỡng và trả về CHÍNH XÁC định dạng JSON sau (không chứa markdown, chỉ trả về chuỗi JSON thô): " +
              "{\"brand\": \"tên thương hiệu nếu có, hoặc 'Không xác định'\", " +
              "\"material\": \"chất liệu chính\", " +
              "\"style\": \"phong cách hoặc kiểu dáng chi tiết\", " +
              "\"estimatedPrice\": \"giá bán lẻ ước tính tiền Việt Nam, dạng chuỗi (VD: '~ 300.000 VNĐ')\"}";

        var requestBody = await BuildMultiImageBody(prompt, files, maxImages: 6, temperature: temperature);
        var raw = await CallGemini(requestBody, primaryModel: modelId);
        var text = ExtractText(raw);

        try
        {
            var result = JsonSerializer.Deserialize<GeminiAiScanResult>(text);
            if (result != null)
                return new AiScanResultResponse(
                    result.Brand ?? "Không xác định",
                    result.Material ?? "Chưa rõ",
                    result.Style ?? "Đang phân tích...",
                    result.EstimatedPrice ?? "Liên hệ",
                    raw);
        }
        catch (Exception ex) { logger.LogWarning("Lỗi parse scan JSON: {Msg}", ex.Message); }

        return new AiScanResultResponse("Không xác định", "Chưa rõ", "Đang phân tích...", "Liên hệ", raw);
    }

    // ── Scan by URLs (backend tự fetch ảnh, tránh CORS ở FE) ──────────────
    public async Task<AiScanResultResponse> ScanImageByUrls(List<string> imageUrls, AiScanType type)
    {
        using var http = new HttpClient();
        var formFiles = new FormFileCollection();
        foreach (var url in imageUrls.Take(6))
        {
            var bytes = await http.GetByteArrayAsync(url);
            var ms = new MemoryStream(bytes);
            var fileName = Path.GetFileName(new Uri(url).AbsolutePath);
            formFiles.Add(new FormFile(ms, 0, bytes.Length, "files", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = "image/jpeg"
            });
        }
        return await ScanImage(formFiles, type);
    }

    // ── Legit Check by URLs (tránh CORS ở FE) ─────────────────────────────
    public async Task<LegitCheckResponse> CheckLegitByUrls(List<string> imageUrls)
    {
        using var http = new HttpClient();
        var formFiles = new FormFileCollection();
        foreach (var url in imageUrls.Take(4))
        {
            var bytes = await http.GetByteArrayAsync(url);
            var ms = new MemoryStream(bytes);
            var fileName = Path.GetFileName(new Uri(url).AbsolutePath);
            formFiles.Add(new FormFile(ms, 0, bytes.Length, "files", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = "image/jpeg"
            });
        }
        return await CheckLegit(formFiles);
    }

    // ── Legit Check ────────────────────────────────────────────────────────
    public async Task<LegitCheckResponse> CheckLegit(IFormFileCollection files)
    {
        EnsureApiKey();
        const string prompt =
            "Bạn là một chuyên gia kiểm định (Authentication Expert) chuyên nghiệp cho các thương hiệu thời trang cao cấp. " +
            "Tôi cung cấp cho bạn các hình ảnh chi tiết của một sản phẩm.\n" +
            "Hãy soi kỹ Logo, Font chữ trên Tag, Đường kim mũi chỉ và tỷ lệ thiết kế. " +
            "So sánh chúng với dữ liệu về hàng chính hãng của thương hiệu này.\n" +
            "Hãy trả về JSON thuần (không markdown, không code block) theo đúng định dạng:\n" +
            "{\"brand\": \"Tên thương hiệu\", \"riskLevel\": \"LOW\", \"redFlags\": [\"danh sách điểm đáng ngờ\"], \"advice\": \"Lời khuyên cho người mua\"}\n" +
            "riskLevel chỉ được là: LOW (Rủi ro thấp/Khả năng cao là chính hãng), HIGH (Rủi ro cao/Nhiều dấu hiệu làm giả), hoặc UNCERTAIN (Không đủ dữ liệu).";

        var requestBody = await BuildMultiImageBody(prompt, files, maxImages: 4, temperature: 0.1);
        var raw = await CallGemini(requestBody);
        var text = ExtractText(raw);

        try
        {
            var result = JsonSerializer.Deserialize<GeminiLegitResult>(text);
            if (result != null)
                return new LegitCheckResponse(result.Brand, result.RiskLevel ?? "UNCERTAIN",
                    result.RedFlags, result.Advice ?? "Không có lời khuyên", raw);
        }
        catch (Exception ex) { logger.LogWarning("Lỗi parse legit JSON: {Msg}", ex.Message); }

        return new LegitCheckResponse(null, "UNCERTAIN", [],
            "Không thể phân tích được, vui lòng chụp ảnh rõ hơn", raw);
    }

    // ── Image Quality ──────────────────────────────────────────────────────
    public async Task<ImageQualityCheckResponse> CheckImageQuality(IFormFile file)
    {
        EnsureApiKey();
        const string prompt =
            "Bạn là chuyên gia kiểm tra chất lượng ảnh sản phẩm thời trang cho sàn thương mại điện tử. " +
            "Hãy phân tích ảnh và trả về JSON thuần (không markdown, không code block) theo định dạng:\n" +
            "{\"passed\": true, \"status\": \"PASS\", \"passed_checks\": [\"Danh sách tiêu chí đạt\"], " +
            "\"failed_checks\": [\"Danh sách tiêu chí chưa đạt\"], \"advice\": \"Lời khuyên ngắn gọn\"}\n" +
            "Các tiêu chí: 1. Độ sắc nét (ảnh không bị mờ) 2. Ánh sáng đủ 3. Sản phẩm chiếm phần lớn khung hình 4. Nền ảnh gọn gàng.\n" +
            "status: PASS (tất cả đạt), WARN (1-2 chưa đạt), FAIL (3-4 chưa đạt). passed = true nếu PASS hoặc WARN.";

        var requestBody = await BuildSingleImageBody(prompt, file, temperature: 0.1);
        var raw = await CallGemini(requestBody);
        var text = ExtractText(raw);

        try
        {
            var result = JsonSerializer.Deserialize<GeminiImageQualityResult>(text);
            if (result != null)
                return new ImageQualityCheckResponse(
                    result.Passed, result.Status ?? "WARN",
                    result.PassedChecks, result.FailedChecks,
                    result.Advice ?? "Không có lời khuyên", raw);
        }
        catch (Exception ex) { logger.LogWarning("Lỗi parse image quality JSON: {Msg}", ex.Message); }

        return new ImageQualityCheckResponse(true, "WARN", null, null,
            "Không thể phân tích chất lượng ảnh, vui lòng thử lại", raw);
    }

    // ── AutoFill ───────────────────────────────────────────────────────────
    public async Task<AiAutoFillResponse> AutoFillFromImages(IFormFileCollection files)
    {
        EnsureApiKey();

        const string prompt =
            "Bạn là chuyên gia phân tích sản phẩm thời trang. Tôi cung cấp ảnh sản phẩm thời trang secondhand. " +
            "Hãy phân tích kỹ và trả về JSON thuần (không markdown) theo định dạng:\n" +
            "{\"name\": \"Tên sản phẩm ngắn gọn\", \"brand\": \"Thương hiệu hoặc Không xác định\", " +
            "\"category\": \"Tên danh mục phù hợp nhất (ví dụ: Áo thun, Áo khoác, Quần Jeans, Váy...)\", " +
            "\"style\": \"Phong cách thời trang bằng Tiếng Việt (VD: Đường phố, Cổ điển, Tối giản, Y2K, Thảo nguyên/Boho, Công sở, Năng động, Thể thao). KHÔNG dùng các từ miêu tả chung chung như 'thời thượng', 'nổi bật', 'cá tính'\", " +
            "\"gender\": \"Nam hoặc Nữ hoặc Khác\", " +
            "\"description\": \"Mô tả chi tiết tiếng Việt 2-4 câu, nêu đặc điểm nổi bật và chất liệu\", " +
            "\"estimatedPrice\": \"Số tiền VNĐ ước tính dạng số nguyên (VD: 350000)\", " +
            "\"material\": \"Chất liệu chính\", \"condition\": \"Tình trạng: Mới/Như mới/Tốt/Bình thường\", " +
            "\"conditionPercentage\": 90, " +
            "\"defects\": [\"MINT\", \"MINOR_FLAW\", \"STAINED\", \"MISSING_BUTTON\", \"TORN\", \"FADED\"], " +
            "\"color\": \"Màu sắc chủ đạo (VD: Đen, Trắng, Đỏ)\"}\n" +
            "Lưu ý cho defects: Trả về một mảng chứa các mã lỗi khớp với hình ảnh. Nếu không có lỗi gì, trả về [\"MINT\"]. " +
            "Lưu ý cho conditionPercentage: Ước lượng độ mới theo phần trăm (số nguyên từ 50 đến 100). " +
            "Ước tính giá theo thị trường secondhand Việt Nam.";

        var requestBody = await BuildMultiImageBody(prompt, files, maxImages: 6, temperature: 0.3);
        var raw = await CallGemini(requestBody);
        var text = ExtractText(raw);

        try
        {
            var aiResult = JsonSerializer.Deserialize<GeminiAutoFillResult>(text);
            if (aiResult == null) throw new InvalidOperationException("AI trả về null");

            // Resolve category
            long? categoryId = null;
            string? resolvedCategory = aiResult.Category;
            if (!string.IsNullOrWhiteSpace(aiResult.Category))
            {
                var catName = aiResult.Category.Trim();
                var existing = await db.Categories.FirstOrDefaultAsync(c =>
                    c.Name.ToLower() == catName.ToLower());
                if (existing != null)
                {
                    categoryId = existing.Id;
                    resolvedCategory = existing.Name;
                }
                else
                {
                    // Tự động tạo danh mục mới giống BE_TWINL
                    var newCat = new Category { Name = catName };
                    var genderLower = (aiResult.Gender ?? "").ToLower();
                    var styleLower  = (aiResult.Style  ?? "").ToLower();
                    string? parentName = null;
                    if (styleLower.Contains("thể thao") || styleLower.Contains("sport"))
                        parentName = "Thể thao";
                    else if (genderLower.Contains("nữ") || genderLower.Contains("nu"))
                        parentName = "Nữ";
                    else if (genderLower.Contains("nam"))
                        parentName = "Nam";

                    if (parentName != null)
                    {
                        var pn = parentName;
                        var parent = await db.Categories.FirstOrDefaultAsync(c =>
                            c.ParentId == null && c.Name.ToLower() == pn.ToLower());
                        if (parent == null)
                        {
                            parent = new Category { Name = pn };
                            db.Categories.Add(parent);
                            await db.SaveChangesAsync();
                        }
                        newCat.ParentId = parent.Id;
                    }
                    db.Categories.Add(newCat);
                    await db.SaveChangesAsync();
                    categoryId = newCat.Id;
                    resolvedCategory = newCat.Name;
                }
            }

            // Resolve colors
            var colorIds   = new List<long>();
            var colorNames = new List<string>();
            if (!string.IsNullOrWhiteSpace(aiResult.Color))
            {
                var colorParts = aiResult.Color
                    .Split(new[] { ',', '-', '/', '&' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.Trim())
                    .Where(p => p.Length > 0);

                foreach (var part in colorParts)
                {
                    // Viết hoa chữ cái đầu giống BE_TWINL
                    var normalized = char.ToUpper(part[0]) + part[1..].ToLower();
                    var color = await db.Colors.FirstOrDefaultAsync(c =>
                        c.Name.ToLower() == normalized.ToLower());
                    if (color == null)
                    {
                        color = new Color { Name = normalized };
                        db.Colors.Add(color);
                        await db.SaveChangesAsync();
                    }
                    colorIds.Add(color.Id);
                    colorNames.Add(color.Name);
                }
            }

            // Map defects
            var defects = (aiResult.Defects ?? [])
                .Select(d => Enum.TryParse<DefectType>(d, true, out var dt) ? (DefectType?)dt : null)
                .Where(d => d.HasValue)
                .Select(d => d!.Value)
                .ToList();

            return new AiAutoFillResponse(
                aiResult.Name ?? "",
                aiResult.Brand ?? "",
                resolvedCategory,
                categoryId,
                aiResult.Style,
                aiResult.Gender,
                aiResult.Description ?? "",
                aiResult.GetEstimatedPrice() ?? "",
                aiResult.Material,
                aiResult.Condition,
                aiResult.GetConditionPercentage(),
                defects,
                aiResult.Color,
                colorIds,
                colorNames,
                raw);
        }
        catch (Exception ex)
        {
            logger.LogError("AutoFill error: {Msg}\nRaw: {Raw}", ex.Message, raw);
            throw new InvalidOperationException("Lỗi phân tích ảnh từ AI: " + ex.Message);
        }
    }

    // ── Validate Slot ──────────────────────────────────────────────────────
    public async Task<object> ValidateImageSlot(IFormFile file, string slotType)
    {
        if (string.IsNullOrEmpty(ApiKey))
        {
            logger.LogWarning("[AI Guard] Không có Gemini API key, bỏ qua pre-validation cho slot: {Slot}", slotType);
            return new { valid = true, message = "Ảnh được chấp nhận." };
        }

        var slotDesc = SlotDescriptions.GetValueOrDefault(slotType, "ảnh sản phẩm thời trang rõ nét");
        var prompt = $"Nhìn vào ảnh này. Nhiệm vụ của bạn là kiểm duyệt ảnh rác. " +
                     $"Đây có phải là {slotDesc} không?\nChỉ trả lời đúng 1 từ: YES hoặc NO.";

        try
        {
            var requestBody = await BuildSingleImageBody(prompt, file, temperature: 0.0, maxOutputTokens: 5);
            var raw    = await CallGemini(requestBody);
            var answer = ExtractText(raw).Trim().ToUpperInvariant();

            var isValid = answer.StartsWith("YES");
            logger.LogInformation("[AI Guard] Slot={Slot}, Answer='{Answer}', Valid={Valid}", slotType, answer, isValid);

            if (isValid) return new { valid = true, message = "Ảnh hợp lệ." };

            var errorMsg = SlotErrorMessages.GetValueOrDefault(slotType, "Ảnh chưa đúng yêu cầu, vui lòng chụp lại.");
            return new { valid = false, message = errorMsg };
        }
        catch (Exception ex)
        {
            logger.LogWarning("[AI Guard] Lỗi validate slot {Slot}: {Msg}", slotType, ex.Message);
            return new { valid = true, message = "Bỏ qua kiểm tra (AI tạm thời không khả dụng)." };
        }
    }

    // ── Classify Side ──────────────────────────────────────────────────────
    public async Task<string> ClassifyImageSide(IFormFile file)
    {
        if (string.IsNullOrEmpty(ApiKey)) return "FRONT_VALID";

        const string prompt =
            "Vai trò (Role): Bạn là một AI chuyên gia kiểm định hình ảnh sản phẩm thời trang. Nhiệm vụ của bạn là phân loại hình ảnh người dùng tải lên thuộc phần nào của sản phẩm (\"Mặt trước\", \"Mặt sau\").\n\n" +
            "Hướng dẫn cốt lõi (Core Instructions):\n\n" +
            "Chấp nhận đa dạng ngữ cảnh (Context Flexibility): Sản phẩm có thể được chụp trải phẳng (flat-lay) HOẶC đang được mặc trên người người mẫu (on-body). Cả hai trường hợp đều hợp lệ. TUYỆT ĐỐI KHÔNG từ chối hình ảnh chỉ vì có sự xuất hiện của cơ thể người.\n" +
            "Bỏ qua yếu tố nhiễu (Noise Tolerance): Bỏ qua các nếp nhăn tự nhiên của vải, độ bóng của ánh đèn flash, hoặc việc khóa kéo chưa được kéo lên kín cổ. Không đánh rớt ảnh nếu tay người mẫu hoặc nếp gấp che khuất một phần nhỏ (dưới 20%) bề mặt áo.\n" +
            "Tiêu chí nhận diện Mặt trước (Front Recognition): Xác nhận là \"Mặt trước\" nếu hình ảnh có các đặc điểm sau:\n" +
            "Nhìn thấy phần ngực, bụng của người mặc (nếu ảnh on-body).\n" +
            "Nhìn thấy cổ áo phía trước, cằm hoặc mặt người mặc.\n" +
            "Có khóa kéo (zipper) ở giữa, hàng khuy áo, hoặc các chi tiết túi ngực, logo trước ngực.\n" +
            "Hiển thị rõ tối thiểu 70% tổng thể phần thân trước.\n" +
            "Tiêu chí nhận diện Mặt sau (Back Recognition): Xác nhận là \"Mặt sau\" nếu hình ảnh có các đặc điểm sau:\n" +
            "Nhìn thấy phần lưng, gáy hoặc phía sau đầu của người mặc.\n" +
            "Bề mặt thân áo liền mạch (không bị chia đôi bởi khóa kéo/khuy).\n" +
            "Có mũ (hood) rũ xuống lưng, hoặc các logo/đường may đặc trưng phía sau lưng áo.\n" +
            "Định dạng Đầu ra (Output Format): Chỉ trả về một trong 3 kết quả sau (không giải thích thêm):\n\n" +
            "FRONT_VALID (Nhận diện thành công mặt trước)\n" +
            "BACK_VALID (Nhận diện thành công mặt sau)\n" +
            "INVALID_IMAGE (Chỉ dùng khi: Không phải quần áo / Quá mờ / Bị che khuất quá 50% không thể nhận diện).";

        try
        {
            var requestBody = await BuildSingleImageBody(prompt, file, temperature: 0.0, maxOutputTokens: 10);
            var raw    = await CallGemini(requestBody);
            var answer = ExtractText(raw).Trim().ToUpperInvariant();
            logger.LogInformation("[AI Classify] Answer='{Answer}'", answer);
            if (answer.Contains("FRONT_VALID")) return "FRONT_VALID";
            if (answer.Contains("BACK_VALID"))  return "BACK_VALID";
            return "INVALID_IMAGE";
        }
        catch (Exception ex)
        {
            logger.LogWarning("[AI Classify] Lỗi: {Msg}", ex.Message);
            return "FRONT_VALID";
        }
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    private void EnsureApiKey()
    {
        if (string.IsNullOrEmpty(ApiKey))
            throw new InvalidOperationException(
                "Tính năng AI yêu cầu điền Gemini:ApiKey trong appsettings.Local.json");
    }

    private static async Task<string> ToBase64Async(IFormFile file)
    {
        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        return Convert.ToBase64String(ms.ToArray());
    }

    private static async Task<string> BuildMultiImageBody(
        string prompt, IFormFileCollection files, int maxImages, double temperature,
        int? maxOutputTokens = null)
    {
        var parts = new List<object> { new { text = prompt } };
        var count = Math.Min(files.Count, maxImages);
        for (var i = 0; i < count; i++)
        {
            var f = files[i]!;
            parts.Add(new
            {
                inlineData = new
                {
                    mimeType = f.ContentType ?? "image/jpeg",
                    data     = await ToBase64Async(f)
                }
            });
        }
        return BuildJsonBody(parts, temperature, maxOutputTokens);
    }

    private static async Task<string> BuildSingleImageBody(
        string prompt, IFormFile file, double temperature, int? maxOutputTokens = null)
    {
        var parts = new List<object>
        {
            new { text = prompt },
            new
            {
                inlineData = new
                {
                    mimeType = file.ContentType ?? "image/jpeg",
                    data     = await ToBase64Async(file)
                }
            }
        };
        return BuildJsonBody(parts, temperature, maxOutputTokens);
    }

    // Serialize thành JSON với camelCase — Gemini API yêu cầu camelCase
    private static string BuildJsonBody(List<object> parts, double temperature, int? maxOutputTokens)
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        var body = new Dictionary<string, object>
        {
            ["contents"] = new[] { new { parts } }
        };

        if (maxOutputTokens.HasValue)
            body["generationConfig"] = new { temperature, maxOutputTokens = maxOutputTokens.Value };
        else
            body["generationConfig"] = new { temperature };

        return JsonSerializer.Serialize(body, options);
    }

    // Gọi Gemini với fallback chain — primaryModel được thử trước, sau đó fallback
    private async Task<string> CallGemini(string jsonBody, string? primaryModel = null)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

        // Xây fallback chain giống BE_TWINL: primaryModel trước, rồi các model dự phòng
        var fallbackModels = primaryModel != null
            ? new[] { primaryModel, ModelFlash, "gemini-3.1-flash-lite", "gemini-2.0-flash", "gemini-1.5-flash-latest" }.Distinct().ToArray()
            : new[] { ModelFlash, "gemini-3.1-flash-lite", "gemini-2.0-flash", "gemini-1.5-flash-latest" };

        var lastError = "";
        foreach (var modelId in fallbackModels)
        {
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{modelId}:generateContent?key={ApiKey}";
            try
            {
                logger.LogInformation("Calling Gemini model={Model}", modelId);
                using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                var response = await http.PostAsync(url, content);

                if (response.IsSuccessStatusCode)
                    return await response.Content.ReadAsStringAsync();

                var errorBody = await response.Content.ReadAsStringAsync();
                lastError = $"HTTP {(int)response.StatusCode}: {errorBody}";
                logger.LogWarning("Model {Model} failed: {Err}", modelId, lastError);

                if ((int)response.StatusCode == 503)
                    await Task.Delay(500);
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                logger.LogWarning("Model {Model} exception: {Msg}", modelId, ex.Message);
            }
        }

        throw new InvalidOperationException("Tất cả Gemini model đều quá tải hoặc lỗi: " + lastError);
    }

    // Trích xuất text từ candidates[0].content.parts[0].text và strip markdown
    private static string ExtractText(string rawResponse)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawResponse);
            var text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString() ?? "";

            if (text.StartsWith("```"))
                text = System.Text.RegularExpressions.Regex.Replace(text, @"```json|```", "").Trim();

            return text;
        }
        catch
        {
            return "";
        }
    }
}
