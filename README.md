<div align="center">
  <img src="https://img.icons8.com/color/120/wedding-rings.png" alt="Logo" width="120" height="120">
  
  # Shubh Match Manager
  
  **A Next-Generation Offline-First Marriage Broker Management System**
  
  [![.NET MAUI](https://img.shields.io/badge/.NET-MAUI-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/en-us/apps/maui)
  [![C# 13](https://img.shields.io/badge/C%23-13.0-239120?style=for-the-badge&logo=c-sharp)](https://docs.microsoft.com/en-us/dotnet/csharp/)
  [![EF Core](https://img.shields.io/badge/EF%20Core-9.0-0078D7?style=for-the-badge&logo=nuget)](https://docs.microsoft.com/en-us/ef/core/)
  [![SQLite](https://img.shields.io/badge/SQLite-Offline-003B57?style=for-the-badge&logo=sqlite)](https://www.sqlite.org/index.html)
  [![License](https://img.shields.io/badge/License-MIT-blue.svg?style=for-the-badge)](LICENSE)
</div>

---

## 📖 Table of Contents
- [Overview](#-overview)
- [Key Features](#-key-features)
- [System Architecture](#-system-architecture)
- [Technology Stack](#-technology-stack)
- [Getting Started](#-getting-started)
- [Localization Engine](#-localization-engine)
- [Database Recovery Protocol](#-database-recovery-protocol)
- [Contributing](#-contributing)

---

## 🌟 Overview

**Shubh Match Manager** is a high-performance, cross-platform enterprise application built for Marriage Brokers and Matchmakers. Designed with a robust **Offline-First Architecture**, it ensures that brokers can securely manage sensitive client data (profiles, matches, and payments) without requiring a constant internet connection. 

The application utilizes the modern MVVM architectural pattern powered by the `.NET CommunityToolkit.Mvvm` source generators for minimal boilerplate and maximum performance.

---

## ⚡ Key Features

- 🔐 **Biometric Security:** Integrated application lock supporting PIN and native device fingerprint/face authentication.
- 🌍 **Real-Time Localization:** Seamlessly switch between **English, Marathi, and Hindi** instantly using a custom XAML markup extension without restarting the app.
- 🎨 **Dynamic Theming:** Deep integration with native System Themes, supporting Light and Dark modes.
- 💑 **Smart Auto-Matching:** Advanced algorithm that pairs candidate profiles based on expectations, age, height, and social details.
- 💳 **Financial Tracking:** Built-in ledger for managing registration fees, matching fees, concessions, and outstanding balances.
- 💾 **Local & Portable Backups:** Automatic daily local SQLite snapshots plus manual backup creation, file sharing/export, and backup file import/restore.

---

## 🏗️ System Architecture

The application strictly adheres to the **Model-View-ViewModel (MVVM)** pattern, ensuring clear separation of concerns, high testability, and maintainability.

```mermaid
graph TD
    UI[XAML Views / Pages] --> |Data Binding| VM[ViewModels]
    VM --> |ICommand| UI
    VM --> |Dependency Injection| Services[Core Services]
    Services --> |EF Core LINQ| Repo[AppDbContext]
    Repo --> |SQLite Provider| DB[(Local SQLite Database)]
    Services -.-> |Platform Channels| Plugins[Biometrics / SecureStorage]
```

<details>
<summary><b>Click to view Domain Entity Relationships</b></summary>

```mermaid
erDiagram
    PROFILE ||--o{ MATCH_RECORD : participates_in
    PROFILE ||--o{ PAYMENT : has
    MATCH_RECORD {
        int Id
        string GroomId
        string BrideId
        string Status
    }
    PAYMENT {
        int Id
        decimal Amount
        string FeeType
    }
```
</details>

---

## 🛠️ Technology Stack

| Category | Technology | Version / Nuget Package |
|:---|:---|:---|
| **Framework** | .NET MAUI | `net10.0` (Windows / MacCatalyst / iOS / Android) |
| **Language** | C# | 13.0 |
| **Architecture** | MVVM | `CommunityToolkit.Mvvm` (v8.4.0) |
| **ORM** | Entity Framework Core | `Microsoft.EntityFrameworkCore.Sqlite` (v9.0) |
| **Biometrics** | Plugin.Fingerprint | `Plugin.Fingerprint` |
| **Dependency Injection**| Microsoft.Extensions.DependencyInjection | Native to MAUI Program |

---

## 🚀 Getting Started

### Prerequisites
- Visual Studio 2022 (17.9+) or VS Code with MAUI extension.
- .NET 10.0 SDK installed.
- Windows 10/11 developer mode enabled.

### Installation

1. **Clone the repository**
   ```bash
   git clone https://github.com/your-org/shubh-match-manager.git
   ```
2. **Restore Dependencies**
   ```bash
   cd "Shubh Match Manager"
   dotnet restore
   ```
3. **Build and Run**
   Press `F5` in Visual Studio or run:
   ```bash
   dotnet build -f net10.0-windows10.0.19041.0
   ```

---

## 🌐 Localization Engine

The application features a custom, high-performance XAML localization engine. 

Instead of traditional `.resx` static binding which requires app restarts, this app utilizes a custom `IMarkupExtension` (`{loc:Translate}`):

```xml
<!-- Example of real-time localized binding in XAML -->
<Label Text="{loc:Translate Dashboard_WelcomeMessage}" />
```

Translations are dynamically pulled from `LocalizationResourceManager.Instance` and trigger `INotifyPropertyChanged` when the user selects a new language from the global `⋮` action menu, instantly re-rendering all active UI trees.

---

## 🛡️ Database Migrations & Recovery Protocol

The application manages its SQLite schema with **Entity Framework Core Migrations** (`Migrations/`) via `DatabaseInitializer.Initialize`:

1. New installs apply all EF Core migrations cleanly (`db.Database.Migrate()`).
2. Existing legacy databases created earlier via `EnsureCreated()` are transparently stamped with the baseline migration in `__EFMigrationsHistory` so data is preserved across updates.
3. Ensures the default `AppSettings` row exists.

---

## 🤝 Contributing

We welcome contributions! Please follow these steps:
1. Fork the project.
2. Create your Feature Branch (`git checkout -b feature/AmazingFeature`).
3. Commit your changes (`git commit -m 'Add some AmazingFeature'`).
4. Push to the Branch (`git push origin feature/AmazingFeature`).
5. Open a Pull Request.

> [!CAUTION]
> Ensure that all ViewModels use `private type _field;` declarations with `[ObservableProperty]` rather than `public partial type Property` to prevent `CS9248` / `MVVMTK0045` source generator conflicts on compilation.

---
<div align="center">
  <br>
  <i>Built with ❤️ using .NET MAUI</i>
</div>
