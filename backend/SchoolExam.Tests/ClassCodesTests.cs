using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace SchoolExam.Tests;

// ===== تست یکپارچه رمزهای ورود کلاس — چند رمز با سهمیه/رمز/ابطال =====
[Collection("api")]
public class ClassCodesEndToEndTests
{
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public ClassCodesEndToEndTests(ApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> LoginTeacher()
    {
        var resp = await _client.PostAsJsonAsync("/api/auth/login",
            new { username = "admin", password = "admin1234", role = (int)SchoolExam.Core.Domain.UserRole.Teacher });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>(Json);
        return body.GetProperty("token").GetString()!;
    }

    private async Task<(string Token, HttpClient Client)> NewStudent(string username, string fullName)
    {
        // v1.3.0: حساب دانش‌آموز فقط توسط معلم ساخته می‌شود (ثبت‌نام باز حذف شد)
        var teacherToken = await LoginTeacher();
        var teacherClient = _factory.CreateClient();
        teacherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var created = await teacherClient.PostAsJsonAsync("/api/auth/students", new { fullName, username, password = "pass1234" });
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        var resp = await _client.PostAsJsonAsync("/api/auth/login",
            new { username, password = "pass1234", role = (int)SchoolExam.Core.Domain.UserRole.Student });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>(Json);
        var token = body.GetProperty("token").GetString()!;
        var c = _factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (token, c);
    }

    [Fact]
    public async Task MultipleClassCodes_QuotaPasswordRevoke_WorkEndToEnd()
    {
        var teacherToken = await LoginTeacher();
        var teacher = _factory.CreateClient();
        teacher.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // ---------- کلاس ----------
        var classResp = await teacher.PostAsJsonAsync("/api/classes", new { name = "کلاس رمزها", password = "master1" });
        Assert.Equal(HttpStatusCode.Created, classResp.StatusCode);
        var classBody = await classResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        var classId = Guid.Parse(classBody.GetProperty("id").GetString()!);
        var masterCode = classBody.GetProperty("code").GetString()!;

        // ---------- ساخت سه رمز ورود ----------
        // A: بدون رمز، سهمیه ۲ — برای دو نفر اول
        var aResp = await teacher.PostAsJsonAsync($"/api/classes/{classId}/codes", new { label = "گروه اول", password = (string?)null, maxUses = 2 });
        Assert.Equal(HttpStatusCode.OK, aResp.StatusCode);
        var a = await aResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        var codeA = a.GetProperty("code").GetString()!;
        var aId = Guid.Parse(a.GetProperty("id").GetString()!);
        Assert.False(a.GetProperty("hasPassword").GetBoolean());

        // B: با رمز، بدون سهمیه
        var bResp = await teacher.PostAsJsonAsync($"/api/classes/{classId}/codes", new { label = "گروه دوم", password = "pw1234", maxUses = 0 });
        var b = await bResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        var codeB = b.GetProperty("code").GetString()!;
        var bId = Guid.Parse(b.GetProperty("id").GetString()!);
        Assert.True(b.GetProperty("hasPassword").GetBoolean());
        // رمز فقط در لحظه ساخت برگردانده شده — پاسخ ساخت شامل رمز متن ساده است
        Assert.Equal("pw1234", b.GetProperty("password").GetString());

        // C: با رمز، سهمیه ۱
        var cResp = await teacher.PostAsJsonAsync($"/api/classes/{classId}/codes", new { label = "گروه سوم", password = "secret9", maxUses = 1 });
        var c = await cResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        var codeC = c.GetProperty("code").GetString()!;
        var cId = Guid.Parse(c.GetProperty("id").GetString()!);

        // ---------- فهرست رمزها ----------
        var listResp = await teacher.GetAsync($"/api/classes/{classId}/codes");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var list = await listResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(3, list.GetArrayLength());
        // فهرست نباید رمز متن ساده داشته باشد
        Assert.False(list[0].TryGetProperty("password", out _));

        // ---------- A: سهمیه ۲ ----------
        var (_, s1) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۱");
        var (_, s2) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۲");
        var (_, s3) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۳");

        var join1 = await s1.PostAsJsonAsync("/api/classes/join", new { code = codeA, password = (string?)null });
        Assert.True(join1.IsSuccessStatusCode, "join1: " + await join1.Content.ReadAsStringAsync());
        var join2 = await s2.PostAsJsonAsync("/api/classes/join", new { code = codeA, password = "" });
        Assert.True(join2.IsSuccessStatusCode, "join2 status: " + (int)join2.StatusCode + " body: " + await join2.Content.ReadAsStringAsync());
        // سهمیه تمام شد
        var join3 = await s3.PostAsJsonAsync("/api/classes/join", new { code = codeA, password = (string?)null });
        Assert.Equal(HttpStatusCode.BadRequest, join3.StatusCode); // ValidationException

        // ---------- B: رمز الزامی ----------
        var (_, s4) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۴");
        var joinNoPw = await s4.PostAsJsonAsync("/api/classes/join", new { code = codeB, password = (string?)null });
        Assert.Equal(HttpStatusCode.Forbidden, joinNoPw.StatusCode);
        var joinBadPw = await s4.PostAsJsonAsync("/api/classes/join", new { code = codeB, password = "wrong" });
        Assert.Equal(HttpStatusCode.Forbidden, joinBadPw.StatusCode);
        var joinOk = await s4.PostAsJsonAsync("/api/classes/join", new { code = codeB, password = "pw1234" });
        Assert.Equal(HttpStatusCode.OK, joinOk.StatusCode);

        // ---------- C: سهمیه ۱ با رمز ----------
        var (_, s5) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۵");
        var cJoin = await s5.PostAsJsonAsync("/api/classes/join", new { code = codeC, password = "secret9" });
        Assert.Equal(HttpStatusCode.OK, cJoin.StatusCode);
        // استفاده دوم از سهمیه ۱ → خطا
        var (_, s6) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۶");
        var cJoin2 = await s6.PostAsJsonAsync("/api/classes/join", new { code = codeC, password = "secret9" });
        Assert.Equal(HttpStatusCode.BadRequest, cJoin2.StatusCode);

        // ---------- آمار مصرف ----------
        var list2 = (await (await teacher.GetAsync($"/api/classes/{classId}/codes")).Content.ReadFromJsonAsync<JsonElement>(Json));
        int UsedOf(string id) =>
            list2.EnumerateArray().First(x => x.GetProperty("id").GetString() == id).GetProperty("usedCount").GetInt32();
        Assert.Equal(2, UsedOf(aId.ToString()));
        Assert.Equal(1, UsedOf(bId.ToString()));
        Assert.Equal(1, UsedOf(cId.ToString()));

        // ---------- ابطال: دانش‌آموز عضو شده با کد ابطال‌شده نمی‌تواند (عضو تازه) ----------
        var revokeResp = await teacher.PostAsync($"/api/classes/{classId}/codes/{bId}/revoke", null);
        Assert.Equal(HttpStatusCode.NoContent, revokeResp.StatusCode);
        var (_, s7) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۷");
        var revokedJoin = await s7.PostAsJsonAsync("/api/classes/join", new { code = codeB, password = "pw1234" });
        Assert.Equal(HttpStatusCode.Forbidden, revokedJoin.StatusCode);

        // فعال‌سازی مجدد
        await teacher.PostAsync($"/api/classes/{classId}/codes/{bId}/enable", null);
        var (_, s8) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۸");
        var enabledJoin = await s8.PostAsJsonAsync("/api/classes/join", new { code = codeB, password = "pw1234" });
        Assert.Equal(HttpStatusCode.OK, enabledJoin.StatusCode);

        // ---------- ریست رمز: رمز جدید کار می‌کند، قدیمی نه ----------
        var resetResp = await teacher.PostAsJsonAsync($"/api/classes/{classId}/codes/{bId}/reset-password", new { password = "newpass1" });
        Assert.Equal(HttpStatusCode.OK, resetResp.StatusCode);
        var reset = await resetResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("newpass1", reset.GetProperty("password").GetString());
        var (_, s9) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۹");
        var oldPwJoin = await s9.PostAsJsonAsync("/api/classes/join", new { code = codeB, password = "pw1234" });
        Assert.Equal(HttpStatusCode.Forbidden, oldPwJoin.StatusCode);
        var newPwJoin = await s9.PostAsJsonAsync("/api/classes/join", new { code = codeB, password = "newpass1" });
        Assert.Equal(HttpStatusCode.OK, newPwJoin.StatusCode);

        // ---------- حذف رمز → ۴۰۴ ----------
        var delResp = await teacher.DeleteAsync($"/api/classes/{classId}/codes/{cId}");
        Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);
        var (_, s10) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۱۰");
        var deletedJoin = await s10.PostAsJsonAsync("/api/classes/join", new { code = codeC, password = "secret9" });
        Assert.Equal(HttpStatusCode.NotFound, deletedJoin.StatusCode);

        // ---------- کد اصلی کلاس هنوز کار می‌کند ----------
        var (_, s11) = await NewStudent("cc" + Guid.NewGuid().ToString("N")[..8], "دانش‌آموز ۱۱");
        var masterJoin = await s11.PostAsJsonAsync("/api/classes/join", new { code = masterCode, password = "master1" });
        Assert.Equal(HttpStatusCode.OK, masterJoin.StatusCode);
        var masterBadPw = await s11.PostAsJsonAsync("/api/classes/join", new { code = masterCode, password = "wrong" });
        Assert.Equal(HttpStatusCode.Forbidden, masterBadPw.StatusCode);

        // ---------- دسترسی معلم دیگر / معلم مالک ----------
        var listForbidden = await s1.GetAsync($"/api/classes/{classId}/codes");
        Assert.Equal(HttpStatusCode.Forbidden, listForbidden.StatusCode); // دانش‌آموز

        // ---------- حذف کلاس همراه رمزها ----------
        var delClass = await teacher.DeleteAsync($"/api/classes/{classId}");
        Assert.Equal(HttpStatusCode.NoContent, delClass.StatusCode);
        var codesAfter = await teacher.GetAsync($"/api/classes/{classId}/codes");
        Assert.Equal(HttpStatusCode.NotFound, codesAfter.StatusCode);
    }
}
