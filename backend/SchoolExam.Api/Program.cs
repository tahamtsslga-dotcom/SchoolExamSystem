using SchoolExam.Api.Startup;

// سرور مستقل — برای توسعه و استقرار بدون رابط کاربری؛ برنامه ویندوز همین پیکربندی را درون خودش میزبانی می‌کند
var host = ServerHostFactory.CreateHost(args);
Console.WriteLine("SchoolExamSystem server is running. http://0.0.0.0:5000");
host.Run();

// برای WebApplicationFactory در تست‌های یکپارچه
public partial class Program { }
