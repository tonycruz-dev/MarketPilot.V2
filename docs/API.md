# API

The ASP.NET Core API uses versioned `/api/v2` routes. OpenAPI is Development-only. Health endpoints are minimal and expose no configuration secrets.

| Area | Route family | Access |
| --- | --- | --- |
| Liveness/readiness | `/health/live`, `/health/ready` | Public, process/host health only |
| Status/public catalogue | `/api/v2/status`, `/api/public/market-overview` | Public allow-listed metadata; public prices remain publication-gated |
| Historical series | `/api/v2/history/{indices\|crypto}/...` | Authenticated viewer policy |
| Analytics | `/api/v2/analytics/...` | Authenticated role/permission policy |
| Providers and collection health | `/api/v2/providers/...` | Authenticated; administrative collection operations restricted |
| Market/research intelligence | `/api/v2/market-data/...`, `/api/v2/research/...`, `/api/v2/intelligence/...` | Authenticated; data source permissions apply |
| Copilot | `/api/v2/ai/...` | Authenticated Copilot policy; streaming POST requires anti-forgery for cookie auth |
| Authentication | `/api/v2/auth/...` | Public sign-in/CSRF steps; account and admin endpoints protected |

The exact endpoint contracts are defined by endpoint mapping and response records under `src/MarketPilot.Api`. Prefer the Development OpenAPI document at `/openapi/v2.json` for the running build. Do not infer that a public route exposes private portfolio or provider prices.

For mutations, send cookies and the current anti-forgery request token using the React API client. Do not disable CSRF validation. Errors use sanitized Problem Details responses; logs must not contain credential or financial payload values.
