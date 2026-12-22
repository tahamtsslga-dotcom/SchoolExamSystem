; =====================================================================
; SchoolExamSystem — Installer (Inno Setup)
; ساخت در CI:  ISCC /DAppVersion=1.1.1 schoolexam.iss
; از نسخهٔ 1.1.1 دیتابیس و فایل‌ها در %LocalAppData%\SchoolExamSystem\data
; (کاربر جاری) نگهداری می‌شوند — همیشه قابل نوشتن، حتی بدون دسترسی مدیریتی.
; دیتای نسخه‌های قدیمی در %ProgramData%\SchoolExamSystem به‌صورت خودکار
; در اولین اجرا کپی می‌شود. هنگام ارتقا دست‌نخورده می‌ماند.
; =====================================================================

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

#define MyAppName "SchoolExamSystem"
#define MyAppNameFa "سامانه مدیریت و نظارت بر آزمون مدرسه"
#define MyAppExe "SchoolExam.exe"

[Setup]
AppId={{7E1C3B90-4F2D-4B7A-9C13-8A5D2E6F1B34}
AppName={#MyAppName}
AppVersion={#AppVersion}
AppVerName={#MyAppName} {#AppVersion}
DefaultDirName={autopf}\SchoolExamSystem
DefaultGroupName={#MyAppNameFa}
UninstallDisplayName={#MyAppNameFa}
OutputDir=Output
OutputBaseFilename=SchoolExam-Windows-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64compatible
ArchitecturesAllowed=x64compatible
PrivilegesRequired=admin
MinVersion=10.0
WizardStyle=modern
SetupIconFile=..\..\windows_app\SchoolExam.Windows.App\Assets\app.ico
ChangesEnvironment=no
DisableDirPage=no

[Languages]
Name: "farsi"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
farsi.CreateDesktopIcon=ایجاد Shortcut روی دسکتاپ
farsi.LaunchProgram=اجرای %{cm_Name} پس از نصب
farsi.RunAfterInstall=

[Files]
; خروجی dotnet publish (self-contained) — شامل همه DLLهای فریم‌ورک
Source: "..\..\out\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppNameFa}"; Filename: "{app}\{#MyAppExe}"
Name: "{group}\Uninstall {#MyAppNameFa}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppNameFa}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "Shortcutها:"

[Run]
; اجرای پس از نصب با دسترسی «کاربر عادی» — نه دسترسی نصاب (admin).
; اگر برنامه بار اول elevated اجرا شود، پوشهٔ داده با ACL مدیریتی ساخته می‌شود
; و اجرای بعدی کاربر عادی با خطای readonly database روبه‌رو می‌شود.
Filename: "{app}\{#MyAppExe}"; Description: "اجرای سامانه مدیریت آزمون"; Flags: postinstall nowait skipifsilent unchecked runasoriginaluser

[UninstallDelete]
; پوشه‌های موقت برنامه — داده اصلی در ProgramData باقی می‌ماند تا در ارتقا حفظ شود
Type: filesandordirs; Name: "{app}"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // داده‌ها (دیتابیس، فایل‌های آزمون، پشتیبان‌ها) عمداً حذف نمی‌شوند.
  // مسیر فعلی: %LocalAppData%\SchoolExamSystem\data — مسیر قدیمی (v1.0.0 تا v1.1.0): %ProgramData%\SchoolExamSystem\data
end;
