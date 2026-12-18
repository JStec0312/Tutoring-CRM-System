# US-074 — Export my personal data

As an authenticated user, I want to download my personal data as JSON so that I can inspect the information stored about me.

[Issue #208](https://github.com/JStec0312/Tutoring-CRM-System/issues/208) · Part of [#159](https://github.com/JStec0312/Tutoring-CRM-System/issues/159).

## API

`GET /api/auth/data-export` requires a bearer token. The account ID comes exclusively from the authenticated `sub` claim. Returns a synchronous JSON attachment with `Cache-Control: no-store`, schema version 1 and UTC export time. Missing authentication returns `401`; missing account returns `404` with code `Users.NotFound`. No database migration is needed.

The controller sends `DataExportCommand` through MediatR. `DataExportHandler` uses no-tracking projections into explicit export DTOs and sequential queries with cancellation. It includes both roles and retained historical records. Empty sections are arrays. This is a sequence of reads, not a transactionally consistent snapshot. Background exports and frontend integration remain outside this story.

## Agreed scope

Eksport obejmuje dane zalogowanego użytkownika. Jeśli konto ma obie role, uwzględnia dane ucznia i korepetytora. Obejmuje również historyczne rekordy nadal przechowywane w systemie.

Pierwsza wersja zwraca plik JSON synchronicznie. Nie zawiera zawartości załączników ani tablic lekcyjnych.

## Dane i źródła

| Zakres danych | Źródło i powiązanie z użytkownikiem |
| --- | --- |
| Konto: ID, e-mail, nazwa użytkownika, role, status, data utworzenia | `UserAccount`, `PersonalProfile`, `UserAccountRole` zalogowanego użytkownika |
| Profile ucznia: ID, nazwa, status, data utworzenia | `Student` przez `UserAccountId` |
| Profil korepetytora: ID, status, data utworzenia | `Tutor` przez `UserAccountId` |
| Współprace: ID, przedmiot, tytuł, stawka, waluta, status, data utworzenia | `TutoringAgreement`, w których użytkownik jest uczniem lub korepetytorem |
| Lekcje: ID, termin, planowany temat, status, data utworzenia, informacje o odwołaniu | `Lesson` powiązane ze współpracami użytkownika |
| Cykle lekcji: dzień tygodnia, godzina, czas trwania, daty początku i końca | `LessonSeries` powiązane ze współpracami użytkownika |
| Konta rozliczeniowe: ID, status, data utworzenia | `BillingAccount` powiązane ze współpracami użytkownika |
| Naliczenia: kwota, waluta, data, status, opis, powiązanie z lekcją i płatnością | `LessonCharge` w tych kontach rozliczeniowych |
| Płatności: kwota, waluta, data, referencja | `Payment` w tych kontach rozliczeniowych |
| Zaproszenia: przedmiot, tytuł, stawka, status, daty utworzenia i ważności | `StudentInvitation` wysłane przez korepetytora lub skierowane na e-mail użytkownika; bez `TokenHash` |
| Metadane własnych materiałów: ID, tytuł, nazwa pliku, typ, rozmiar, status, data utworzenia | `LearningMaterial` przez `UploadedByUserAccountId`; dane pliku z `FileDescriptor` |
| Przypisania materiałów: materiał, współpraca, lekcja, status, data przypisania | `MaterialAssignment` dotyczące współprac użytkownika |
| Sesje: daty utworzenia, wygaśnięcia i unieważnienia, IP, przeglądarka | `RefreshToken` przez `UserAccountId`; bez hashy i powiązań tokenów |
| Data eksportu i wersja formatu | Generowane podczas eksportu |

## Treści wymagające osobnego przeglądu

Poniższe treści nie wchodzą do automatycznego eksportu pierwszej wersji. Ich udostępnienie wymaga osobnej oceny, w tym ochrony danych innych osób. Nie oznacza to ich wyłączenia z prawa dostępu do danych.

| Zakres | Źródło |
| --- | --- |
| Prywatne notatki o współpracy | `TutoringAgreement.PrivateNotes` |
| Temat, omówiony materiał i ocena postępów | `LessonNote.Topic`, `LessonNote.CoveredTopics`, `LessonNote.StudentProgress` |
| Zawartość tablicy lekcyjnej | `LessonWhiteboard.SceneJson` |
| Zawartość załączników | Pliki wskazane przez `LearningMaterial.File` i `StorageLocation` |

## Ograniczenia

- Nie eksportujemy haseł, hashy, tokenów, sekretów ani wewnętrznych ścieżek magazynu plików.
- Drugiego uczestnika opisujemy lokalnym identyfikatorem i rolą, bez kopiowania jego e-maila i profilu konta.
- Eksport korepetytora nie jest zbiorcznym eksportem pełnych profili jego uczniów.
- Opisy naliczeń są generowane przez system. Referencje płatności i powody odwołania są eksportowane w kontekście współpracy dostępnej uczestnikowi. Eksport nie analizuje ani nie redaguje automatycznie danych osób trzecich wpisanych w wolnym tekście.
- Ten zakres opisuje funkcję eksportu, a nie pełną realizację wszystkich obowiązków wynikających z art. 15 RODO.

Źródło zasad dotyczących prawa dostępu i ochrony praw innych osób: [wytyczne EROD 01/2022](https://www.edpb.europa.eu/system/files/documents/2023-04/edpb_guidelines_202201_data_subject_rights_access_v2_en.pdf).

## Implementation

- [Controller](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/DataExport/DataExportController.cs): authentication subject, MediatR dispatch, JSON download and cache headers.
- [Command](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/DataExport/DataExportCommand.cs): authenticated account identifier.
- [Handler](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/DataExport/DataExportHandler.cs): account-scoped database projections and UTC export time.
- [Response](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/DataExport/DataExportResponse.cs): explicit versioned export contract, without entity serialization.
- [Integration tests](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/DataExport/DataExportTests.cs).

The JSON sections are `account`, `roles`, `students`, `tutors`, `agreements`, `lessons`, `series`, `billingAccounts`, `charges`, `payments`, `invitations`, `materials`, `materialAssignments`, and `sessions`. Optional values are null. Enum values are strings. IDs link the exported records; no other participant's account ID or email is included. `materials` includes uploads owned by the account, while `materialAssignments` includes assignments in its collaborations. Invitation recipients are matched against the account's stored email; former email addresses are not available in the current model.

## Acceptance criteria and validation

- Authentication is required and a client-supplied account ID cannot change the export owner.
- Both participant roles can export their collaborations, including historical records; a dual-role account receives both profiles.
- Empty sections remain JSON arrays; missing rates and optional references are supported.
- Credentials, token hashes, storage paths, agreement notes, lesson notes, whiteboard scenes and binary file contents are excluded.
- The response is a JSON attachment with `Cache-Control: no-store`, `schemaVersion` and `exportedAtUtc`.
- Queries propagate cancellation and do not modify application data.

Run from `TutoringManagementSystem` with Docker available:

```powershell
dotnet test Tutoring.IntegrationTests/Tutoring.IntegrationTests.csproj --no-restore -m:1 -p:OutputPath=bin/ExportTests/ --filter FullyQualifiedName~DataExportTests
```

The separate output directory avoids conflicts with a running local API. Tests cover unauthenticated access, empty sections, cross-account isolation for both participant roles, billing, dual roles, invitations, series, material ownership and assignments, nullable fields, attachment headers and sensitive-field exclusion.

## Limits

The export is buffered in memory and has no dedicated rate limit. Large-account latency and memory use have not been benchmarked. It does not provide a transactional snapshot across sections. Background jobs, temporary download storage, frontend integration and content requiring manual review remain outside this implementation.

Validation result: all 5 DataExport integration test cases passed on SQL Server using Testcontainers. Build succeeded; existing dependency/analyzer warnings remain.
