### Future-date disabling is not exercised by normal verification

- **Changed surface:** the transaction-history calendar now renders dates after today as disabled — `src/Pos.App/Components/Pages/TransactionHistory.razor:62-67`.
- **Impacted consumer or site:** the `/history` page’s date-selection flow, which reloads orders through `CalendarChanged` and `IOrderStore.ByDateAsync` — `src/Pos.App/Components/Pages/TransactionHistory.razor:295-310`.
- **Existing test evidence:** `Pos.slnx:2-9` contains only `tests/Pos.Core.Tests`; that test project references `Pos.Core` and `Pos.Data`, but not `Pos.App` — `tests/Pos.Core.Tests/Pos.Core.Tests.csproj:27-30`. The documented verification command likewise runs only that project — `README.md:16-20`.
- **Missing verification:** no normal test renders the history calendar and asserts that a date after today produces a disabled input and cannot initiate selection.
- **Demonstration:** removing or inverting the new `Disabled` predicate would leave future dates visibly interactive. Clicking one would then be silently rejected by `CalendarChanged`, while the existing Core/Data test path would still pass because it does not execute the page.
- **Consequence:** users can be presented with selectable-looking future dates that do nothing.
- **Suggested test shape:** render the page with its store dependency, inspect tomorrow’s calendar input for `disabled`, and verify it cannot trigger a store reload.
