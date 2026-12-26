using Panel.Tests;
using Panel.Core;
using Panel.Core.ViewModels;
using Xunit;

// ===== v1.3.0: مدیریت دانش‌آموزان در پنل =====
public class StudentsViewModelTests
{
    private static (ApiClient Api, FakeServerHandler Handler) Setup()
    {
        var handler = new FakeServerHandler();
        var api = new ApiClient(new System.Net.Http.HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        return (api, handler);
    }

    [Fact]
    public async Task CreateStudent_ShowsCredentialsMessage_AndReloads()
    {
        var (api, handler) = Setup();
        handler.Map("/api/auth/students", new { id = "00000000-0000-0000-0000-0000000000a1", username = "zahra01", fullName = "زهرا کریمی", role = 2 },
            method: "POST");
        handler.Map("/api/auth/students", new[]
        {
            new { id = "00000000-0000-0000-0000-0000000000a1", username = "zahra01", fullName = "زهرا کریمی", role = 2 }
        });
        var vm = new StudentsViewModel(api);
        vm.NewFullName = "زهرا کریمی";
        vm.NewUsername = "zahra01";
        vm.NewPassword = "secret123";

        await vm.CreateCommand.ExecuteAsync(null);

        Assert.Contains("zahra01", vm.Message);
        Assert.Contains("دانش‌آموز بدهید", vm.Message);
        Assert.True(vm.Students.Count == 1);
        Assert.Equal("زهرا کریمی", vm.Students[0].FullName);
    }

    [Fact]
    public async Task ResetPassword_WithoutSelection_ShowsPrompt()
    {
        var (api, handler) = Setup();
        handler.Map("/api/auth/students", Array.Empty<object>());
        var vm = new StudentsViewModel(api);
        vm.ResetPassword = "newpass9";

        await vm.ResetCommand.ExecuteAsync(null);

        Assert.Contains("انتخاب کنید", vm.Message);
        Assert.Empty(handler.Calls.Where(c => c.Contains("reset-password")));
    }

    [Fact]
    public async Task ResetPassword_WithSelection_CallsEndpoint()
    {
        var (api, handler) = Setup();
        handler.Map("/api/auth/students", Array.Empty<object>());
        handler.Map("/api/auth/students/00000000-0000-0000-0000-0000000000a1/reset-password",
            new { ok = true }, System.Net.HttpStatusCode.NoContent, method: "POST");
        var vm = new StudentsViewModel(api);
        await vm.LoadAsync();
        vm.Students.Add(new SchoolExam.Core.Dtos.UserDto(
            Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "zahra01", "زهرا کریمی", SchoolExam.Core.Domain.UserRole.Student));
        vm.SelectedStudent = vm.Students[0];
        vm.ResetPassword = "newpass9";

        await vm.ResetCommand.ExecuteAsync(null);

        Assert.Contains("بازنشانی شد", vm.Message);
        Assert.Contains("reset-password", string.Join(",", handler.Calls));
    }
}
