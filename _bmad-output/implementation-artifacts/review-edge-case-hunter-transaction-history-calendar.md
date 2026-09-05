Read `C:\Users\DELL\source\repos\Pos\_bmad\render\bmad-build\pos-0b45e17592bd\3cb8da4f57ab262e8cda/review-prompts/edge-case-hunter.md` completely and follow it as your review instructions.

Review content:

diff --git a/src/Pos.App/Components/Pages/TransactionHistory.razor b/src/Pos.App/Components/Pages/TransactionHistory.razor
index e609863..fbd4200 100644
--- a/src/Pos.App/Components/Pages/TransactionHistory.razor
+++ b/src/Pos.App/Components/Pages/TransactionHistory.razor
@@ -43,7 +43,7 @@
-                                        @for (var month = 1; month <= 12; month++)
+                                        @foreach (var month in Enumerable.Range(1, 12))
@@ -51,7 +51,7 @@
-                                        @for (var year = CalendarFromYear; year <= CalendarToYear; year++)
+                                        @foreach (var year in Enumerable.Range(CalendarFromYear, CalendarToYear - CalendarFromYear + 1))
@@ -64,7 +64,8 @@
                                           Selected="@_date"
                                           Today="@Today"
-                                          @onchange="CalendarChanged" />
+                                          Disabled="@(date => date > Today)"
+                                          @oninput="CalendarChanged" />

Do not invoke any skill. If the instruction file is unreadable, report that exact failure and stop. Return only the review result.
