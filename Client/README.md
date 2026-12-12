# MarketPilot V2 React client

The current React application for MarketPilot V2. Project overview, setup, testing, financial-data semantics, and security boundaries are documented in the repository [README](../README.md) and `docs/`.

Install the locked dependencies with `npm ci`. Run `npm test -- --run` and `npm run build` before review. The local startup helper `tools/start-frontend.ps1` selects port 5175 and proxies same-origin API requests to port 5196. API credentials belong only in server-side configuration; no secret may be stored in `VITE_*` variables.
