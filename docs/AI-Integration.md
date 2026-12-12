# AI Integration

MarketPilot uses `Microsoft.Copilot.SDK` server-side with the owner's existing GitHub Copilot subscription. The preferred configured model is `gpt-6-luna`; available models are discovered at runtime. The API reports when the preferred model is unavailable rather than silently falling back.

The model is used for conversational financial research, market explanations, and briefing composition. Explicit tools cover approved public research and allow-listed, bounded financial queries. The SDK is not granted unrestricted shell, filesystem, database, network, or broker access. Private portfolio and provider market-data disclosure use separate disabled-by-default approvals; neither is enabled by this documentation.

```mermaid
sequenceDiagram
  participant User
  participant React
  participant API as Authenticated AI endpoint
  participant Tools as Server allow-list
  participant Research as Official public sources
  participant Copilot as GitHub Copilot SDK
  User->>React: Ask research question
  React->>API: Authenticated, anti-forgery-protected stream request
  API->>Copilot: Prompt + authorized model + approved tools
  opt Tool call requested and policy enabled
    Copilot->>Tools: Invoke named bounded function
    Tools->>Research: Retrieve allowed public source
    Research-->>Tools: Source items / status / timestamps
    Tools-->>Copilot: Validated result and citation metadata
  end
  Copilot-->>API: Stream text and verified source metadata
  API-->>React: Sanitized stream events
  React-->>User: Render answer and expandable verified sources
```

Official research source status and source metadata are represented by API contracts and validated by the backend. Model-authored links are not treated as verified citations. Responses can stream and carry a conversation identifier; conversation ownership is scoped by authenticated user. Token/usage logging is bounded and should not contain prompts or secret values.

Live model status is not proof of a successful response. Phase 8A.3 automated tests passed, but the requested live prompt, streaming, follow-up, new conversation, briefing, analytics entry point, deletion, and cancellation checks require the owner's authenticated session. Do not claim a live response until verified. See [Security](Security.md) for disclosure safeguards.
