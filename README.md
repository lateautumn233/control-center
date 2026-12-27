# Warsaw 控制中心

WinUI 3 / .NET 10 程式，顯示電池充放電狀態，並調整刷新率、亮度、電源模式和風扇。自含式發佈，手機上不需要安裝執行環境，也不需要管理員權限。

| 頁面 | 內容 | 資料來源 |
|---|---|---|
| 充電 | 淨功率、曲線（5 分 / 30 分 / 2 小時）、電壓、溫度、容量、健康度 | 標準電池介面 `IOCTL_BATTERY_QUERY_*`，Warsaw 上為 `ACPI\CLFN0007` |
| 顯示與效能 | 刷新率（10 秒未確認自動還原）、亮度、電源模式 | `ChangeDisplaySettingsEx`、WMI、`powrprof` |
| 風扇 | 自動溫控（四點曲線，可拖動調整）、停轉、51–98% 無段手動轉速，標稱轉速、SoC 溫度、故障原因 | 風扇驅動 `wfan`（`ACPI\CLFN0011`），原始碼在 `~/Project/drivers/fan` |
| 裝置 | 有問題的裝置，以及主要裝置的驅動版本 | CfgMgr、登錄檔 |
| 設定 | 系統匣、登入時啟動、CSV 記錄 | `%LOCALAPPDATA%\WarsawControl` |

風扇頁需要 `wfan` 0.2 以上。曲線圖實線是升溫時的轉速，虛線是降溫時的轉速，兩者相差「降速差」。拖動圓點，或選點後用滑桿調整，停手後自動儲存到驅動。風扇沒有測速回授，RPM 是由占空比估算的標稱值。

電流由功率除以電壓換算，不是量測值。驅動沒有回報的數值顯示為「—」。

VBUS、輸入限流、FCC 和限流原因目前只出現在 `qcpmicglink8750` 的偵錯輸出，需要驅動提供唯讀查詢介面後才能加入。9 V 開關仍限有人值守使用，未放進介面。

## 建置

在裝有 .NET 10 SDK 的 Windows 上執行：

```powershell
.\build.ps1 -Test              # 測試並產生 out\WarsawControl-arm64
.\build.ps1 -Arch x64          # 在 x64 電腦上檢查介面用
```

將整個輸出目錄複製到手機，執行 `WarsawControl.exe`。

`--demo` 使用標示清楚的示範資料。`--shot 目錄` 在桌面範圍外繪製各頁並存成 PNG，可搭配 `--light` 或 `--dark`。未處理的錯誤寫入 `%LOCALAPPDATA%\WarsawControl\crash.txt`。
