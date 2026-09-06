# Review summary: receipt printing and e-invoice completion flow

## Findings fixed during review

- Order detail did not load persisted receipt/e-invoice status before the cashier clicked an action. Fixed by adding `IReceiptCompletionService.StatusAsync` and showing persisted statuses in `OrderDetailDialog`.
- Transaction history did not surface durable receipt/e-invoice summaries. Fixed by loading completion statuses for visible day orders and showing print/invoice status lines in the status column.
- Settings lacked a printer test action. Fixed by adding a compact `In thử` action that sends a file-preview test receipt through the configured printer profile.
- Manual e-invoice issue always sent `BuyerInfo(Declined: true)`. Fixed by adding buyer name/tax/email fields in the order detail dialog and sending populated buyer information when provided.

## Residual notes

- Real printer transports and real HĐĐT provider integration remain intentionally out of scope; the implementation ships file-preview and sandbox adapters only.
- Delivery resend/status-check UI is represented in service contracts and provider/storage foundations, but the current visible UI exposes issue/status summaries rather than a full delivery-management workflow.

## Verification after fixes

- `dotnet test` passed: Core 97 passed, App 33 passed, E2E 3 skipped.
- `dotnet build` passed: 0 warnings, 0 errors.
