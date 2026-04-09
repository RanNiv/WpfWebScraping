# AGENTS.md

## Project Intent

This application provides a single-column article workspace. The user pastes or edits an article address, runs the capture workflow, and then reviews the saved articles list on the same page.

## Core UI Requirements

- Keep the main experience centered on the top address box and the run button.
- Make the address input clearly visible and large enough for long links.
- Use WebView2 for the saved articles list and article display.
- Keep the saved articles list readable and let it use the full available width.
- Keep the view/delete actions available from the saved list.
- Keep the vocabulary list visible in the reader workflow and preserve the vocabulary edit, reload, open-file, save, and delete actions.

## Execution Settings

- Treat the address entered in the UI as the only article URL source for the first-stage workflow.
- Do not use `PlaywrightSettings.json` as the active URL source.
- Keep `PlaywrightSettings.json` focused on extraction hints and other non-URL metadata needed for content selection.
- Use the configured `contentSelector` as a hint, but keep the UI address authoritative.

## Capture Workflow

- `Run Playwright` means:
  - navigate to the website address entered in the UI
  - extract the article content
  - transfer the extracted result into `Articles.html`
- When extracting content for the archive, keep only header tags and paragraph tags, except for `ul.blog_entry__key-points-item-list`.
- Validate that the entered address is a valid `http` or `https` URL before running the capture flow.
- Open the address in the browser, fetch the page HTML, and parse it with `AngleSharp`.
- If the configured selector is present, use it as the preferred content root.
- If the selector is missing or does not match, fall back to the extractor's built-in article-root heuristics.

## Markdown Corpus

- Treat `Articles.md` as a separate Markdown source file for PDF generation and LLM analysis.
- Keep `Articles.html` as the archive UI and saved-article storage used by the app.
- When copying an article into `Articles.md`, append it as a clean Markdown entry with a clear divider between articles.
- If `Articles.md` is regenerated or cleared, keep its structure consistent so downstream PDF and LLM workflows can consume it without extra cleanup.

## Implementation Notes

- Keep the solution simple and maintainable.
- Favor async code for network and parsing work.
- Handle invalid URLs, browser launch failures, and network failures with clear UI feedback.
- Use `Microsoft.Web.WebView2` version `1.0.3856.49` for the WebView2-based UI.
- Keep dependencies minimal and document why any new dependency is needed.
- Use the existing article archive and reader flow for browsing saved content.

## Validation

- Confirm `PlaywrightSettings.json` parses cleanly after any change.
- Confirm the app builds successfully after UI or workflow changes.
- Confirm the UI-only address path is used for capture, not any JSON URL.
- Confirm the capture workflow still saves a readable entry into `Articles.html`.
- Confirm `Articles.md` remains a Markdown-only source file and does not replace the archive UI flow.
- If the configured selector changes or stops matching, update the selector and revalidate before archiving new content.
