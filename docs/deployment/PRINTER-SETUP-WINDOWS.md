# POS-80C 80mm receipt printer on Windows

Owner: deployment · Applies to: Beans & Bills POS (Uno desktop), Windows 10/11

The printer is detected as a **USB print-class device** (`USB\VID_0483&PID_5743`, service `usbprint`,
class 07/01/02). On this machine the queue is installed as **`POS-80C`** (driver `Generic / Text Only`, port `USB001`)
and the app prints to it through the `WindowsRaw` adapter, which spools the ESC/POS bytes with the RAW datatype —
verified by a real sale whose print job is recorded as `Printed`.

The app now supports three receipt transports: `WindowsRaw` (Windows queue, raw bytes), `Tcp9100` (network printer)
and `FilePreview` (artefact for training/support). `UsbCom` remains unsupported because this device exposes no COM
port.

## One-time setup (needs an Administrator)

Run the helper **as Administrator** (right-click → *Run with PowerShell* on an elevated shell):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\install-pos80c-printer.ps1
```

What it does:

1. Ensures the built-in `Generic / Text Only` driver exists (raw ESC/POS must not be re-rendered by a
   raster driver such as the IPP/Universal Print Class driver).
2. Creates the queue **`POS-80C`** on the existing `USB001` port.
3. Prints a short ESC/POS test page (`ESC @` … `GS V` cut) so paper and code page can be checked.

Manual equivalent (do **not** use *Printers & scanners → Add device*, which installs the IPP driver that re-renders
and breaks raw ESC/POS):

```powershell
Add-PrinterDriver -Name "Generic / Text Only"
Add-Printer -Name "POS-80C" -DriverName "Generic / Text Only" -PortName "USB001"
```

## Configure the POS

`Cài đặt → Máy in & HĐĐT → Đơn vị bán hàng & Máy in hóa đơn`:

| Field | Value |
| --- | --- |
| Adapter | `WindowsRaw` (Windows queue) |
| Device / queue name | `POS-80C` (exactly as in *Printers & scanners*) |
| Paper width | 80 mm |
| Code page | 1258 (Vietnamese) |
| Copies | 1 |
| Feed & cut | On |
| Auto print after payment | On |
| Timeout | 5 s |

Then press **In bản thử** (test print). A correct result prints Vietnamese diacritics correctly and cuts the paper.

If the queue name changes, update the adapter's device name; a wrong name is reported as a print failure and the
sale still completes (verified by `UnoReceiptPrinterEndpointTests.WindowsRawAdapter_MissingQueue_ReportsFailureButKeepsTheSale`).

## Cash drawer

A drawer wired to the printer's RJ11 port fires from the ESC/POS pulse `ESC p 0 25 250` that the app sends through the
same transport on a cash sale (Cài đặt → *Tự động mở két khi thanh toán tiền mặt*) and from the audited manual
open action (permission `CashDrawerOpen`). A card sale never pulses the drawer — covered by
`UnoReceiptPrinterEndpointTests.CardSale_DoesNotPulseTheCashDrawer`.

## Network or serial variant

- **Ethernet/Wi-Fi (recommended for shops with several terminals):** adapter `Tcp9100`, host = printer IP,
  port `9100`. This path is fully exercised in automation by
  `UnoReceiptPrinterEndpointTests.Tcp9100Adapter_SendsEscPosStreamWithOrderCodeToThePrinter`, which asserts a real
  ESC/POS stream (`ESC @` init, shop header, VAT line, order code, `GS` cut).
- **Serial/COM:** only if the device exposes a virtual COM port (it currently does **not**; the USB interface is
  bound to `usbprint`). If you add a USB-serial adapter, use adapter `UsbCom` with the COM port and the printer's
  baud rate (POS-80C is usually 9600 or 19200 8-N-1).

## Verification checklist on real paper

1. Test print from settings: Vietnamese diacritics, no clipped columns, paper cut at the end.
2. Sell one item with cash: the receipt prints automatically and the total on paper matches the screen.
3. Reprint from `Lịch sử` (needs `Receipts.Reprint`): the copy is marked as a reprint.
4. Unplug the printer and sell again: the sale completes, the app reports the print failure, and replugging +
   reprint reproduces the receipt.
5. 58 mm roll: change paper width to 58 and confirm the columns reflow.

Record the results in `docs/testing/features/` for the receipt/printing feature and update
`docs/testing/UNO-E2E-STATUS.md`.

## Blank paper: paper advances and is cut, but nothing is printed

This was observed on the shop's `POS-80C` (2026-12-11) and is **not** a software fault. The evidence chain, in order:

| Step | Command | Result |
| --- | --- | --- |
| Spooler accepts and delivers the job | winspool RAW, 17,297 bytes full-black raster | event 307 `printed`, `Win32 error 0x0`, `written=17297/17297` |
| Device executes our ESC/POS | payload ends with `ESC d` feed + `GS V 66 0` cut | paper advances and is **cut** every time |
| Plain ASCII with no ESC codes (`MARK-ST5`) | RAW | **nothing printed** |
| Text made with max heating (`ESC 7 255 20 2`, bold, double size) | RAW | **nothing printed** |
| Full-black raster 576 × 240 dots | `GS v 0` | **nothing printed** |
| Thermal paper check | scratch with a fingernail | coating **does darken** (genuine thermal paper) |
| Firmware identity / status | `IOCTL_USBPRINT_GET_1284_ID`, `DLE EOT 1/4`, `GS I 1/2/3` | `1284ID failed winerr=1`; status answers are 1 meaningless byte → clone firmware without bidirectional support |
| Vendor and Epson self-test triggers (`1F 1B 1F`, `GS ( A`) | RAW | **nothing printed** |

Because a full-black raster at maximum heating prints nothing while the cutter still fires, no byte sequence can produce output: the thermal head is not energising. Software work on this path is finished.

Physical causes to check, in order:

1. **Paper installed with the coated side away from the head** — flip the roll 180° so the side that darkens under a fingernail faces the print head (the metal bar under the lid, against the rubber roller), then reprint.
2. **Wrong or weak power supply** — an 80 mm thermal head needs **24 V ≥ 2 A** (3 A preferred). Feed motor and cutter run on far less current, so a 5 V/12 V adapter produces exactly "cuts but prints blank". Compare the printer label (`DC 24V xA`) with the adapter label (`Output xV xA`).
3. **Print head connector / dead head** — if 1 and 2 are ruled out (and the printer's own button self-test, hold FEED while powering on, also prints blank), the head or its flex cable has failed: repair or replace the unit.
4. **Label/black-mark mode** — a printer configured for gapped labels waits for a mark and can feed and cut without printing. The button self-test page lists the DIP/paper-type configuration; switch it back to receipt/continuous paper.

Do not spend more time on adapter/codepage settings for this symptom: they can garble or shorten a receipt, but they cannot produce a completely white page while the cutter works.
