# SchoolExamSystem — School Exam Management & Monitoring System

> **راهنمای فارسی:** [README.fa.md](README.fa.md)

A complete system for creating, running and **live-monitoring classroom exams** over a school's LAN — no internet required.

## Components

| Component | Technology | Description |
|---|---|---|
| **Teacher app + Server** | WPF (.NET 10) + ASP.NET Core | Windows application that hosts the REST/SignalR server on the school network and provides a professional admin panel |
| **Student app** | Flutter / Dart / Riverpod / Material 3 | Persian RTL Android app with full offline support |
| **Database** | SQLite (EF Core) | Ready to upgrade to PostgreSQL |

## Features

- Classes (unique join code + password), students and teachers management
- Exam builder with images and PDFs, assignment to a class, server-authoritative central timer
- Live monitoring: student screen sharing with the official Android permission flow (MediaProjection), grid view with zoom
- Full event log: join, paper received, app exit, internet lost/restored, screen share stopped, device clock tampering detection & reporting (no absolute security guarantee)
- Server-side locked timer: losing internet does not stop the exam timer
- Offline event queue + automatic resync with unique event IDs (no duplicate reports)
- Per-student reports + grade management
- Dashboard, network/server settings, backups
- Dark/Light mode, minimal design, Vazirmatn font

## Quick start — Windows server

1. Download `SchoolExam-Windows-Setup-x.y.z.exe` from [Releases](https://github.com/tahamtsslga-dotcom/SchoolExamSystem/releases) and install.
2. Run the app; the server starts on `http://0.0.0.0:5000` (configurable in Settings → Network).
3. The panel shows the machine's LAN IP; share it with students.

## Student app (Android)

1. Download `SchoolExam-Android-x.y.z.apk` from Releases (the current build is **debug/unsigned-signed** — exact signing status is stated in each release description).
2. Allow installing from unknown sources.
3. The phone must be on the same school Wi-Fi/LAN. Enter the server address in the app (e.g. `http://192.168.1.10:5000`).

## Repository layout (Monorepo)

```
SchoolExamSystem/
├── mobile_app/        Flutter student app
├── windows_app/       Windows teacher panel + server host
├── backend/           ASP.NET Core (API + SignalR + EF Core)
├── shared/            Shared API/SignalR contract
├── docs/              Persian technical docs
├── scripts/           build scripts + Inno Setup installer
└── .github/workflows/ CI/CD and release publishing
```

## Docs

- [Architecture](docs/ARCHITECTURE.md) (Persian)
- [API & SignalR reference](docs/API.md) (Persian)
- [Server setup](docs/SETUP-SERVER.md) (Persian)
- [Connecting phones](docs/CONNECT-PHONE.md) (Persian)
- [Troubleshooting](docs/TROUBLESHOOTING.md) (Persian)
- [Security notes](docs/SECURITY-NOTES.md) (Persian)

## Local development

```bash
# Backend + tests
cd backend && dotnet test

# Mobile app
cd mobile_app && flutter pub get && flutter test

# Windows panel (run on Windows only)
cd windows_app && dotnet build
```

## License

MIT — see [LICENSE](LICENSE).
