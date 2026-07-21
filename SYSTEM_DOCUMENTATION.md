# Shubh Match Manager — System Architecture & Technical Documentation

---

## 📌 Executive Summary

**Shubh Match Manager** is an offline-first cross-platform mobile application built using **.NET MAUI 10**, **Entity Framework Core 9.0**, and **SQLite**. 

Unlike consumer matrimonial apps, **Shubh Match Manager** is specifically engineered for **Marriage Brokers (Matchmakers)** to:
1. Manage detailed Groom (`SM-M-XXXX`) and Bride (`SM-F-XXXX`) candidate profiles.
2. Perform automated weighted compatibility matching (0–100% score).
3. Schedule family meetings and track match progression.
4. Maintain financial ledgers for Groom and Bride sides with **broker custom charges**, **quantity-based billing**, and **historical snapshot rate auditability** (concession vs. extra charge tracking).
5. Ensure data protection with **SHA-256 PIN lock**, **biometric authentication**, **local database backups**, and **daily background Cloud Backups (Google Drive / Apple iCloud)** with **first-time app launch restore**.
6. Support multi-language operation (**Marathi as default**, Hindi, English).

---

## 🛠️ Technology Stack & Dependencies

- **Framework**: .NET MAUI 10 (`net10.0-android`, `net10.0-ios`, `net10.0-maccatalyst`, `net10.0-windows10.0.19041.0`)
- **Database ORM**: Entity Framework Core 9.0 (`Microsoft.EntityFrameworkCore.Sqlite`)
- **SQLite Engine**: `SQLitePCLRaw.bundle_e_sqlite3` (v2.1.11)
- **MVVM Framework**: `CommunityToolkit.Mvvm` v8.4.0 (`[ObservableProperty]`, `[RelayCommand]`, `ObservableObject`)
- **UI Framework**: `CommunityToolkit.Maui` v14.2.2 (SourceGen XAML Inflation)
- **Security & Biometrics**: `Plugin.Fingerprint` v3.0.0-beta.1 & System `Cryptography` (SHA-256)
- **Localization**: `.resx` Resource Assemblies (`AppResources.resx`, `AppResources.mr.resx`, `AppResources.hi.resx`)

---

## 📂 Project Directory Structure

```
ShubhMatchManager/
├── App.xaml / App.xaml.cs           # Application entry point, theme initialization & initial route handler
├── AppShell.xaml / AppShell.xaml.cs # Tabbed navigation shell & route registry
├── MauiProgram.cs                   # Service registration, Dependency Injection (DI) & EF migration
├── ShubhMatchManager.csproj         # Multi-targeted .NET MAUI project file
│
├── Models/                          # Domain Data Entities & Schemas
│   ├── Profile.cs                   # Candidate profiles (Gender, SM-M/F ID, Physical, Professional, Social)
│   ├── FeeCategory.cs               # System fee types + broker custom categories (SupportsQuantity, Icon)
│   ├── Payment.cs                   # Payment account, PaymentLineItem & PaymentHistory models
│   ├── MatchRecord.cs               # Matches between Groom & Bride candidates
│   ├── Meeting.cs                   # Arranged family meeting schedules
│   ├── Marriage.cs                  # Final marriage records & case closure details
│   ├── Document.cs                  # Photo, horoscope & identity document metadata
│   ├── AppSettings.cs               # Agency profile, language, theme & PIN/biometric settings
│   └── Enums.cs                     # Gender, MaritalStatus, MatchStatus, PaymentSide, PaymentMode, VarianceType
│
├── Data/
│   └── AppDbContext.cs              # EF Core DbContext, indexes, relationships & seed data (12 default fees)
│
├── Services/                        # Business Logic & Data Access Layer
│   ├── ProfileService.cs            # Candidate profile CRUD, search filter engine & local file storage
│   ├── MatchService.cs              # Match lifecycle management & background auto-match generation
│   ├── PaymentService.cs            # Financial ledger upserts, quantity calculations & receipt history
│   ├── ReportService.cs             # Dashboard metrics, income charts & financial variance totals
│   ├── BackupService.cs             # Instant local SQLite WAL checkpointing, database copy & restore
│   ├── CloudBackupService.cs        # Daily background sync check to Google Drive & Apple iCloud
│   ├── SecurityService.cs           # SHA-256 PIN hashing, salt generation & biometric unlock
│   └── LocalizationService.cs       # Dynamic culture switcher (Marathi default, Hindi, English)
│
├── Features/                        # Feature-based Page & ViewModel Modules
│   ├── Onboarding/                  # FirstRunRestorePage & ViewModel (First-time app launch cloud restore)
│   ├── Lock/                        # LockPage & ViewModel (6-digit PIN grid + Biometric unlock)
│   ├── Dashboard/                   # DashboardPage & ViewModel (9 gradient stat cards & quick actions)
│   ├── Profiles/                    # ProfileListPage, ProfileDetailPage & AddEditProfilePage + ViewModels
│   ├── Search/                      # SearchPage & MatchResultsPage + ViewModels
│   ├── Payments/                    # PaymentListPage, PaymentDetailPage & AddPaymentPage + ViewModels
│   ├── Matches/                     # MatchListPage & MatchDetailPage + ViewModels
│   ├── Marriages/                   # MarriageListPage & MarriageDetailPage + ViewModels
│   ├── Reports/                     # ReportsPage & ViewModel (Income & Financial Variance charts)
│   └── Settings/                    # SettingsPage & ViewModel (Broker profile, fees, backup & security)
│
├── Helpers/                         # Utility Classes & Algorithms
│   ├── Constants.cs                 # Indian states, religions, education levels & database path
│   ├── ProfileIdGenerator.cs        # Auto-formatter for SM-M-0001 / SM-F-0001 IDs
│   └── MatchCompatibilityCalculator.cs # 7-criterion weighted scoring algorithm (0–100%)
│
└── Converters/
    └── Converters.cs                # Value converters (GenderToColor, StatusToColor, CurrencyFormat, VarianceToColor, etc.)
```

---

## 🗄️ Database Architecture & Data Schemas

### 1. `Profile` Entity
- **ID Format**: Auto-generated string ID formatted as `SM-M-XXXX` for males and `SM-F-XXXX` for females.
- **Fields**: Full Name, Gender, Date of Birth, Age (computed), Height (cm), Weight (kg), Marital Status, Religion, Caste, Sub-Caste, Mother Tongue, Education, Occupation, Annual Salary, Business Details, City, State, Address, Mobile Number, Parent Contact, Photo Path, Horoscope Path, Expectations, Notes, IsActive, IsFavorite.
- **Indexes**: `Gender`, `Religion`, `City`, `IsActive`.

### 2. `FeeCategory` Entity
- **Seeded System Categories** (Cannot be deleted):
  1. `Registration Fee` (Default: ₹500)
  2. `Matching Fee` (Default: ₹2,000)
  3. `Meeting Fee` (Default: ₹500)
  4. `Marriage Success Fee` (Default: ₹10,000)
  5. `Extra Meeting` (Default: ₹500)
  6. `Horoscope Matching` (Default: ₹200)
  7. `Home Visit` (Default: ₹1,000)
  8. `Premium Match Search` (Default: ₹2,000)
  9. `VIP Service` (Default: ₹5,000)
  10. `Background Verification` (Default: ₹1,500)
  11. `Document Verification` (Default: ₹500)
  12. `Personal Mobile Number` (Default: ₹200)
- **Broker Custom Categories**: The broker can add unlimited custom fee categories via **Settings → Custom Charges** without developer changes.
- **Fields**: `Name`, `DefaultAmount`, `SupportsQuantity` (bool), `Icon` (emoji), `IsSystemCategory` (bool), `IsActive` (bool), `SortOrder`.

### 3. `Payment` & `PaymentLineItem` Entities
- **Ledger Model**: Each `Payment` is tied to a candidate `Profile` and a `PaymentSide` (`Groom` or `Bride`).
- **`PaymentLineItem` (Historical Audit Protection)**:
  - `DefaultAmountSnapshot`: Captures the category default unit rate at the moment the item is created. **This snapshot is NEVER altered** if the broker changes global fee defaults later in Settings.
  - `ChargedAmount`: The unit price the broker decided to charge for this candidate.
  - `Quantity`: Number of units (e.g., `3 × Extra Meeting`).
  - `TotalCharged`: Computed as `ChargedAmount × Quantity`.
  - `CustomTitle`: Optional string override (e.g. typing a custom charge title on the fly like *"Extra Phone Follow-up"*).
  - `PaidAmount`: Total amount received so far for this line item.
  - `BalanceDue`: Computed as `TotalCharged - PaidAmount`.

---

## 💰 Financial Engine & Concession Audit Logic

When recording a charge in `AddPaymentViewModel.cs`:
1. The broker selects a fee category (or types a custom title) and enters `ChargedAmount` & `Quantity`.
2. Real-time calculation determines the total:
   $$\text{Total Charged} = \text{ChargedAmount} \times \text{Quantity}$$
3. Variance against default snapshot is calculated per unit:
   $$\text{Unit Variance} = \text{ChargedAmount} - \text{DefaultAmountSnapshot}$$
4. **Variance Highlights**:
   - $\text{ChargedAmount} < \text{DefaultAmountSnapshot}$: Highlighted as **🟢 Concession Given** (e.g., `🟢 Concession: ₹500 (25% off)`).
   - $\text{ChargedAmount} > \text{DefaultAmountSnapshot}$: Highlighted as **🟡 Extra Charge / Surcharge** (e.g., `🟡 Extra Charge: ₹200`).
   - $\text{ChargedAmount} = \text{DefaultAmountSnapshot}$: Displayed as `✓ Standard Rate`.

---

## 🤖 Match Compatibility Scoring Algorithm

The `MatchCompatibilityCalculator.cs` evaluates any Male and Female profile pair across 7 weighted criteria yielding a score from 0% to 100%:

$$\text{Total Compatibility Score} = \sum \text{Criterion Weight}$$

| Criterion | Max Points | Scoring Rule |
| :--- | :---: | :--- |
| **Religion** | 25 pts | 25 pts if exact match; 0 pts otherwise. |
| **Caste** | 20 pts | 20 pts if exact match; 0 pts otherwise. |
| **Location** | 15 pts | 15 pts if same City; 8 pts if same State; 0 pts otherwise. |
| **Age Difference** | 15 pts | 15 pts if $\le 3$ years; 10 pts if $\le 5$ years; 5 pts if $\le 7$ years; 0 pts otherwise. |
| **Education** | 10 pts | 10 pts if exact level; 5 pts if adjacent level. |
| **Marital Status** | 10 pts | 10 pts if exact match (e.g. Never Married to Never Married). |
| **Sub-Caste** | 5 pts | 5 pts if exact match. |

- **Auto-Match Engine**: When a profile is saved in `ProfileService`, `IMatchService.RunAutoMatchForProfileAsync()` calculates compatibility scores against all active opposite-gender candidates and creates auto-matches for scores $\ge 40\%$.

---

## 💾 Local & Cloud Backup Architecture

```
 ┌───────────────────────────────────────────────────────────────────┐
 │                       ICloudBackupService                         │
 └─────────────────┬───────────────────────────────┬─────────────────┘
                   │                               │
       ┌───────────▼───────────┐       ┌───────────▼───────────┐
       │ Android (Google Drive)│       │    iOS (iCloud Drive) │
       │ Private AppData Scope │       │ Ubiquitous Container  │
       └───────────────────────┘       └───────────────────────┘
```

1. **Local SQLite Backup (`BackupService.cs`)**:
   - Executes `PRAGMA wal_checkpoint(FULL);` to flush write-ahead log pages.
   - Copies `shubhmatch.db3` to `FileSystem.AppDataDirectory/backups/shubhmatch_backup_{yyyyMMdd_HHmmss}.db3`.
   - Supports 1-tap restore and backup deletion in Settings.
2. **Cloud Backup & First-Run Restore (`CloudBackupService.cs` & `FirstRunRestorePage`)**:
   - Checks daily (`LastCloudBackupTimestamp` check on launch/resume).
   - Syncs database to **Google Drive AppData folder** (Android) or **Apple iCloud Ubiquitous Container** (iOS).
   - On initial launch on a new device (`IsInitialSetupDone == false`), prompts the broker:
     *"Existing cloud backup found on Google Drive / iCloud from [Date]. Restore profiles?"*

---

## 🔒 Security & Localization

1. **App Lock**:
   - 6-digit Security PIN stored as a SHA-256 hash with a unique installation salt.
   - Biometric fingerprint unlock via `Plugin.Fingerprint`.
   - Auto-locks app when backgrounded or resumed if PIN is enabled.
2. **Localizations**:
   - Strongly-typed `.resx` resources in `Resources/Localization/`.
   - **Default Language**: Marathi (`AppResources.mr.resx`).
   - Also includes Hindi (`AppResources.hi.resx`) and English (`AppResources.resx`).

---

## 🚀 Setup & Build Instructions

### Prerequisites
- .NET 10 SDK installed (`dotnet --version` >= 10.0.100)
- MAUI Workload installed (`dotnet workload install maui`)

### Building the Project
```bash
# Clean restore
dotnet restore

# Build for Windows
dotnet build -f net10.0-windows10.0.19041.0

# Build for Android
dotnet build -f net10.0-android
```

---

## 📄 Documentation Files Summary

- **`SYSTEM_DOCUMENTATION.md`**: Complete system architecture, data models, algorithm definitions, and workflow diagrams.
- **`README.md`**: Project overview, module compliance checklist, and quick start guide.
- **`walkthrough.md`**: Implementation history, scenario verifications, and feature walkthrough.
- **`cloud_backup_plan.md`**: Dedicated Google Drive and Apple iCloud background backup & first-run restore specification.
