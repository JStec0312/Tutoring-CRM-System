# Azure Blob Storage with SAS

The API supports `Local` and `AzureBlob` file storage through the same `IFileStorage` contract. Selection happens at startup in `FileStorageServiceCollectionExtensions`. Azure authentication is configured when creating the singleton `BlobContainerClient`; storage operations do not depend on SAS directly. Switching to Entra later changes client construction, not the database or API contracts.

## Configuration

Local storage remains the default and requires `FileStorage:RootPath`. It does not require Azure options. Set `FileStorage:Provider` to `AzureBlob` to select Azure. Unknown provider names fail at startup; `Azure` is not a valid provider name.

```json
{
  "FileStorage": {
    "Provider": "AzureBlob"
  },
  "AzureBlobStorage": {
    "ContainerUri": "https://tutoringcrmdev.blob.core.windows.net/materials"
  }
}
```

Supply `AzureBlobStorage__SasToken` through backend secret configuration. Use the SAS token, not a URL containing it. The container URI must be HTTPS, identify one container, and contain no query, fragment or user information. Never put SAS credentials into frontend configuration, logs or versioned files.

Use a container-scoped SAS allowing read, create, write and delete operations over HTTPS. Listing is not needed by this provider because the application lists material metadata from SQL Server. Set and monitor expiry; after replacing an environment variable, restart the API to rebuild the client. Configured options are validated only for the selected provider. Startup validates configuration syntax, not the SAS signature, permissions, expiry or network access.

The `materials` container must already exist and remain private. The application does not create containers or configure public access. A SAS is access control, not a cost cap; verify the subscription spending limit separately.

## Behavior

Upload remains a request-response operation: validate and authorize, await blob upload, save metadata to SQL Server, then return `201`. No background upload jobs are introduced. A generated GUID plus normalized extension is stored as the key. Original file names and metadata remain in SQL Server. Upload never overwrites an existing blob.

Downloads return a network stream owned by the caller. A missing blob maps to `FileNotFoundException`, matching the existing API handler. Deletion includes snapshots and is idempotent for a missing blob. Missing containers, expired credentials and service failures are not treated as successful deletion. SDK request failures are translated to `IOException` with the HTTP status, excluding SDK response bodies and credential-bearing URLs. Cancellation propagates unchanged. No fallback to local storage occurs after Azure errors.

The existing upload handler compensates for SQL persistence failure by deleting a successfully uploaded blob. An ambiguous transfer failure or process crash may still leave an orphan blob; no reconciliation job is introduced here. Azure soft-delete retention can retain removed content beyond its disappearance from the CRM.

## Deployment and migration

This change does not switch the VPS, provision Azure resources, configure a live SAS, or migrate files. Before enabling Azure on a deployed API, pass the provider, container URI and SAS into the API container, back up existing files, copy them under exactly the storage keys recorded in SQL, verify content, and perform a final sync with material writes paused. Keep the local copy until verification completes. Switching the provider alone does not migrate files. Once new Azure writes occur, rollback also requires synchronizing those changes back.

## Verification

`AzureBlobFileStorageTests` uses replaceable SDK clients to verify upload/read/delete, missing-blob behavior, error sanitization, key validation, cancellation and waiting for upload completion without contacting Azure. `FileStorageRegistrationTests` verifies provider selection and option validation. Existing local storage tests remain applicable.

Run from `TutoringManagementSystem`:

```powershell
dotnet test Tutoring.UnitTest/Tutoring.UnitTest.csproj --filter "FullyQualifiedName~AzureBlobFileStorageTests|FullyQualifiedName~FileStorageRegistrationTests|FullyQualifiedName~LocalFileStorageTests"
```

Live Azure verification remains necessary after configuring credentials. Existing material API integration tests exercise authorization and persistence using local storage.

Validation in this change: build succeeded and all 30 focused unit cases passed. The material integration suite compiled, but all 54 selected cases were blocked in fixture initialization because Docker was unavailable (`docker_engine` connection timeout); no API assertions ran. No live Azure operations were performed.
