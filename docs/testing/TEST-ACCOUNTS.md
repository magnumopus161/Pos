# Test accounts and roles

Owner: QA / Test Architect  
Last verified: 2026-09-10  
Scope: local POS desktop test/UAT database only

> These are sample local test credentials for non-production databases. Do not reuse them for customer data, production stores, provider portals, tax/e-invoice systems, or Commercial cloud tenants.

## Password rule for local POS testing

Local POS user passwords are intentionally simple for operator/UAT convenience: the app only requires the password field to be non-empty. The examples below all use the same password unless a test case needs a different value.

Default test password: `1`

## Bootstrap account

On a clean database, create the first administrator at `/setup`:

| Display name | Username | Password | Role | Purpose |
|---|---|---|---|---|
| Quản trị UAT | `admin` | `1` | Quản trị viên | Full setup, role/account creation (`Users.Manage`, `Roles.Manage`), every permission claim, emergency fallback. |

## Roles and accounts to create from `/users`

After logging in as `admin`, open `/users`, create the roles below, then create the matching users.

| Display name | Username | Password | Role to assign | Permission coverage / purpose |
|---|---|---|---|---|
| Thu ngân UAT | `cashier` | `1` | Thu ngân | Sales access, checkout, close shift baseline cashier flow. |
| Quản lý ca UAT | `shift-manager` | `1` | Quản lý ca | Sales, checkout, close shift, reports/orders/history, discount override, cash drawer/reprint. |
| Quản lý thực đơn UAT | `catalog` | `1` | Quản lý thực đơn | Catalog/menu/category/options/combo/settings VAT/catalog validation. |
| Kế toán UAT | `accounting` | `1` | Kế toán | Orders/history, daily reports, cash ledger view/create/reverse, financial corrections view/create/approve. |
| Kho UAT | `inventory` | `1` | Kho | Inventory, supplier, stock movement, recipe and stock override checks. |
| Marketing UAT | `marketing` | `1` | Marketing & khách hàng | Promotions, pricing, customer lookup, loyalty redeem, price override. |
| HĐĐT UAT | `einvoice` | `1` | Hóa đơn điện tử | E-invoice issue/manage sandbox and configuration checks. |
| Dữ liệu & hỗ trợ UAT | `data-support` | `1` | Dữ liệu & hỗ trợ | Data import/onboarding, backup/restore/export, settings, support diagnostics, cloud sync config. |
| Đặt bàn UAT | `reservations` | `1` | Đặt bàn | Reservation view/manage/override/deposit flows. |
| Nhân sự UAT | `workforce` | `1` | Nhân sự | Attendance clock/view/manage, scheduling and workforce export. |
| Đơn online UAT | `online` | `1` | Đơn online | Online order mapping/exception/workflow and waiter LAN access. |

## Suggested custom role permission sets

Use the role editor permission checkboxes with these claims:

### Quản lý ca

- `Sales.Access`
- `Sales.Checkout`
- `Shifts.Close`
- `Reports.Orders`
- `Reports.History`
- `Discount.Apply`
- `Discount.OverrideLimit`
- `CashDrawer.Open`
- `Receipts.Reprint`

### Quản lý thực đơn

- `Catalog.Manage`
- `Settings.Manage`
- `Reports.Orders`
- `Reports.History`

### Kế toán

- `Reports.Orders`
- `Reports.History`
- `CashLedger.View`
- `CashLedger.Create`
- `CashLedger.Reverse`
- `FinancialCorrections.View`
- `FinancialCorrections.Create`
- `FinancialCorrections.Approve`
- `Payments.Reconciliation.View`
- `Payments.Reconciliation.Resolve`

### Kho

- `Sales.Access`
- `Inventory.Override`
- `Catalog.Manage`
- `Reports.Orders`

### Marketing & khách hàng

- `Sales.Access`
- `Discount.Apply`
- `Promotions.Manage`
- `Pricing.Manage`
- `Pricing.Override`
- `Customers.Lookup`
- `Loyalty.Redeem`
- `Reports.Orders`

### Hóa đơn điện tử

- `Invoices.Issue`
- `Invoices.Manage`
- `Reports.Orders`
- `Reports.History`

### Dữ liệu & hỗ trợ

- `Data.BackupManage`
- `Data.ImportManage`
- `Settings.Manage`
- `Support.Diagnostics`
- `CloudSync.Manage`

### Đặt bàn

- `Reservations.View`
- `Reservations.Manage`
- `Reservations.Override`
- `Reservations.Deposits`
- `Sales.Access`

### Nhân sự

- `Workforce.Attendance.Clock`
- `Workforce.Attendance.View`
- `Workforce.Attendance.Manage`
- `Workforce.Schedule.Manage`
- `Workforce.Export`

### Đơn online

- `OnlineOrders.Manage`
- `Waiter.Access`
- `Sales.Access`
- `Reports.Orders`

## Negative test accounts

Create these only when executing auth/permission denial scenarios:

| Display name | Username | Password | Role | State | Expected result |
|---|---|---|---|---|---|
| Tài khoản bị khóa UAT | `locked` | `1` | Thu ngân | Deactivated | Login rejected with the generic login error. |
| Quyền tối thiểu UAT | `minimal` | `1` | Custom role with only `Sales.Access` | Active | Can open sales screen but cannot checkout/admin/report by direct URL. |

## Cleanup

Before handing a database to another tester, either reset to a clean test database or deactivate temporary negative-test accounts. Never copy these credentials into production documentation or screenshots containing customer data.
