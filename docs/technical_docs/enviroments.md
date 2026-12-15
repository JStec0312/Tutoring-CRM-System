# Web API environments

| Environment | Runtime | Uploads |
| --- | --- | --- |
| Local | IDE / local Docker | TutoringManagementSystem/storage / Docker volume api-storage |
| Dev | VPS | api_storage mounted at /app/storage |

Only Local enables Scalar, OpenAPI and Expo localhost CORS. R2 migration is tracked in #187.
