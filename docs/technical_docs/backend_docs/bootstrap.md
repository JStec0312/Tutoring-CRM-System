# Development Data Bootstrap


**This permanently deletes every row in every table of `TutoringDb`.** It keeps the schema, so no migration or security re-initialization is needed afterward; run the seed script again if needed. SQL Server refuses `TRUNCATE TABLE` on a table referenced by a foreign key, so the script temporarily disables all foreign key constraints, deletes every row, and then re-enables and revalidates the constraints.

The bootstrap creates a deterministic set of development data. Entity IDs are hardcoded so the same IDs can be reused in API clients and manual database queries.


## Test Accounts

| Type | ID | Email | Password |
|---|---|---|---|
| Tutor account | `00000000-0000-0000-0000-000000000001` | `stecu03@gmail.com` | `Password123!` |
| Student Anna account | `00000000-0000-0000-0000-000000000002` | `student1.dev@test.pl` |
| Student Piotr account | `00000000-0000-0000-0000-000000000003` | `student2.dev@test.pl` |
| Parent account | `00000000-0000-0000-0000-000000000004` | `parent.dev@test.pl` | `Password123!` |

The same password applies to all development accounts. The Parent account is active and initially has no linked students. Sign in as `parent.dev@test.pl`, invite `student1.dev@test.pl` or `student2.dev@test.pl`, then accept the emailed link using that student's account.

Running `bootstrap/bootstrap.sql` again adds the Parent account to an existing bootstrap without duplicating sample lessons, agreements or payments. The script was verified on the recreated local development database after applying all 35 migrations. It sets QUOTED_IDENTIFIER ON explicitly so inserts work with filtered indexes when executed through sqlcmd.

## Domain Data

| Entity | ID | Details |
|---|---|---|
| Tutor | `00000000-0000-0000-0000-000000000101` | Development Tutor |
| Student | `00000000-0000-0000-0000-000000000201` | Anna Nowak |
| Student | `00000000-0000-0000-0000-000000000202` | Piotr Kowalski |
| Student | `00000000-0000-0000-0000-000000000203` | Manual Student, no user account |
| Tutoring Agreement | `00000000-0000-0000-0000-000000000301` | Mathematics (Anna), 100 PLN/h, Active |
| Tutoring Agreement | `00000000-0000-0000-0000-000000000302` | Physics (Piotr), 120 PLN/h, Active |
| Tutoring Agreement | `00000000-0000-0000-0000-000000000303` | Programming (Manual Student), no hourly rate, Suspended |
| Tutoring Agreement | `00000000-0000-0000-0000-000000000304` | English (Anna), 80 PLN/h, Active, no billing account |
| Lesson | `00000000-0000-0000-0000-000000000401` | Mathematics, completed 7 days ago, 1h, has a lesson note, charge paid |
| Lesson | `00000000-0000-0000-0000-000000000402` | Mathematics, missed |
| Lesson | `00000000-0000-0000-0000-000000000403` | Mathematics, cancelled by the student |
| Lesson | `00000000-0000-0000-0000-000000000404` | Scheduled Mathematics lesson |
| Lesson | `00000000-0000-0000-0000-000000000405` | Scheduled Physics lesson |
| Lesson | `00000000-0000-0000-0000-000000000406` | Mathematics, completed 14 days ago, 1h, charge paid |
| Lesson | `00000000-0000-0000-0000-000000000407` | Mathematics, completed 1 day ago, 45 min, charge unpaid |
| Lesson | `00000000-0000-0000-0000-000000000408` | Physics, completed 5 days ago, 90 min, charge unpaid |
| Lesson | `00000000-0000-0000-0000-000000000409` | Physics, cancelled by the tutor |
| Lesson | `00000000-0000-0000-0000-000000000410` | Scheduled English lesson with a planned topic |
| Billing Account | `00000000-0000-0000-0000-000000000501` | Mathematics agreement billing account |
| Lesson Charge | `00000000-0000-0000-0000-000000000502` | 100 PLN for lesson `401`, paid |
| Lesson Charge | `00000000-0000-0000-0000-000000000503` | 100 PLN for lesson `406`, paid |
| Lesson Charge | `00000000-0000-0000-0000-000000000504` | 75 PLN for lesson `407`, unpaid |
| Billing Account | `00000000-0000-0000-0000-000000000505` | Physics agreement billing account |
| Lesson Charge | `00000000-0000-0000-0000-000000000506` | 180 PLN for lesson `408`, unpaid |
| Lesson Note | `00000000-0000-0000-0000-000000000701` | Note for lesson `401` |

Charges `502` and `503` are settled by a single payment (200 PLN, reference `DEV-TRANSFER-001`). Its ID is generated and not fixed.
