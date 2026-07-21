# 💍 Shubh Match Manager (.NET MAUI 10)

**Shubh Match Manager** is a specialized offline-first mobile application built for **Marriage Brokers (Matchmakers)** to manage candidate profiles, calculate weighted match compatibility, schedule meetings, track payments with custom charges & concessions, and maintain automated daily backups.

---

## 📚 Technical Documentation

For complete, in-depth technical documentation covering system architecture, entity models, financial audit engines, auto-match scoring algorithms, and security setup, see:

📄 **[SYSTEM_DOCUMENTATION.md](file:///d:/Study/Mobile%20Apps/Shubh%20Match%20Manager/SYSTEM_DOCUMENTATION.md)**

---

## ⭐ Key Features

- **Profile Management**: Groom (`SM-M-XXXX`) & Bride (`SM-F-XXXX`) candidates with physical, professional, social, contact, and expectation details.
- **Match Compatibility Engine**: 7-criterion weighted scoring (0–100%) with automatic match generation.
- **Financial Ledger & Custom Charges**: Supports quantity multiplier, custom charge titles, default rate snapshot protection, and real-time **🟢 Concession Given** vs **🟡 Extra Charge** audit tracking.
- **Meeting & Marriage Lifecycle**: Stage tracking from Suggested $\to$ Contacted $\to$ Meeting $\to$ Accepted $\to$ Married 🎉.
- **Security & Multi-Language**: 6-digit PIN grid + fingerprint biometric unlock. Supports **Marathi (Default)**, Hindi, and English.
- **Local & Cloud Backup**: Instant local SQLite WAL backup + daily background backup (Google Drive & Apple iCloud) with first-run onboarding restore.

---

## 🚀 Quick Build & Run

```bash
# Restore NuGet dependencies
dotnet restore

# Build for Windows
dotnet build -f net10.0-windows10.0.19041.0

# Build for Android
dotnet build -f net10.0-android
```
