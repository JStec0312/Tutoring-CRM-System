# General development rules

Write the simplest correct code, following KISS and applying SOLID pragmatically. Code must be easy for a junior developer to understand. Prefer explicit if/else statements over ternary operators, descriptive names, and small functions with one clear responsibility. Avoid clever one-liners, nested ternaries, unnecessary abstractions, layers, dependencies, and unrelated refactoring. Follow the existing project structure and reuse shared components where appropriate. Keep necessary validation, error handling, and security checks.

Prefer the smallest correct change. Before modifying code, inspect the existing implementation, understand established project conventions, and identify affected tests. Prefer existing project conventions over generic best practices when both approaches are valid.

Do not weaken tests to make them pass. Do not delete failing tests without understanding why they fail. Verify changes by building and running relevant tests when possible. Report failures clearly instead of hiding or bypassing them.

When changing architecture or domain design, explain the reasoning before making substantial changes. When answering a question, explain the problem in both domain and technical terms.

## Modern Web Guidance

Before implementing or updating HTML, CSS, web UI, or client-side JavaScript, load and follow the `modern-web-guidance` skill. This includes accessibility, forms, dialogs, layout, animation, browser APIs, performance, security, and dates/timezones. Search for relevant guidance first, retrieve matching guides, apply them, and verify the implementation against them. Do not rely on remembered guide IDs or invent search results.

Use focused, action-oriented English queries of 2–5 words for one capability at a time, without framework or product names. For example:

```sh
npx -y modern-web-guidance@latest search "confirmation modal dialog" --skill-version 2026_11_10-47b4c80e
npx -y modern-web-guidance@latest retrieve "<id returned by search>"
```

On Windows use `npx.cmd`; prefer `pnpx` if available, without `-y`. Follow the full skill's rules for browser compatibility, fallbacks, verification, and reporting. If the skill or command is unavailable, disclose the limitation and consult current official platform documentation; do not claim to have used guidance you could not retrieve.

Do not invoke Modern Web Guidance for backend-only changes, infrastructure, scripts, tooling-only configuration, tests, or trivial copy/rename tasks. Use `legacy-scan` only when explicitly asked for broad modernization or a legacy-pattern scan.

## Current library documentation (Context7)

Use Context7 MCP for library, framework, SDK, API, CLI tool, or cloud-service documentation, including syntax, configuration, setup, migrations, and library-specific debugging.

1. Start with `resolve-library-id`, providing the library name and what to look up, unless the user supplies an exact library ID.
2. Select the closest relevant match using name, description, source reputation, snippet coverage, and benchmark score. Prefer a version-specific ID when the user specifies a version.
3. Call `query-docs` with that ID and a focused query for one concept. Use separate queries for separate concepts unless their interaction is the subject.
4. Base the answer or implementation on the retrieved documentation.

Do not invoke Context7 for general programming concepts, business-logic debugging, code review, refactoring without library-specific questions, or scripts that do not require library documentation. If Context7 is unavailable, disclose that and use current official documentation instead; do not invent tool calls or results.
