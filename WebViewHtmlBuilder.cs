using System.Net;
using System.Text;
using System.Text.Json;

namespace WpfWebScraping;

internal static class WebViewHtmlBuilder
{
    public static string BuildSavedArticlesHtml(
        IReadOnlyList<ArticleArchiveTopic> topics,
        string statusText,
        IReadOnlySet<string> copiedArticleIds)
    {
        return BuildHtmlDocument(
            "Saved Articles",
            $"""
            <main class="page-shell">
              <section class="archive-summary">
                <div>
                  <h1 class="archive-summary__title">Saved Articles</h1>
                  <p class="archive-summary__subtitle">Drag article titles to reorder them. Edit topic headings in place.</p>
                  <p class="archive-summary__status">{HtmlEncode(statusText)}</p>
                </div>
                <div class="archive-summary__actions">
                  <button type="button" class="button button--primary" onclick="addTopic()">Add topic</button>
                </div>
              </section>
              <section class="archive-list" id="archive-list">
                {BuildTopicSections(topics, copiedArticleIds)}
              </section>
            </main>
            """,
            ArchiveStylesheet,
            ArchiveScript);
    }

    public static string BuildArticleHtml(ArticleArchiveEntry? entry)
    {
        var content = entry is null
            ? """
              <section class="article-empty">
                <h2>Article not found</h2>
                <p>The saved article could not be located in the archive.</p>
              </section>
              """
            : entry.RawContent;

        return BuildHtmlDocument(
            entry?.DisplayTitle ?? "Saved Article",
            $"""
            <main class="reader-shell">
              {content}
            </main>
            """,
            ReaderStylesheet);
    }

    private static string BuildTopicSections(IReadOnlyList<ArticleArchiveTopic> topics, IReadOnlySet<string> copiedArticleIds)
    {
        var builder = new StringBuilder();
        foreach (var topic in topics)
        {
            builder.AppendLine(BuildTopicSection(topic, copiedArticleIds));
        }

        return builder.ToString();
    }

    private static string BuildTopicSection(ArticleArchiveTopic topic, IReadOnlySet<string> copiedArticleIds)
    {
        var builder = new StringBuilder();
        var topicId = HtmlAttributeEncode(topic.Id);
        var topicTitle = HtmlEncode(topic.Title);

        builder.AppendLine($"<section class=\"archive-topic\" data-topic-id=\"{topicId}\" data-topic-title=\"{topicTitle}\">");
        builder.AppendLine("  <header class=\"archive-topic__header\">");
        builder.AppendLine("    <div class=\"archive-topic__heading-group\">");
        builder.AppendLine($"      <h2 class=\"archive-topic__heading\" contenteditable=\"true\" spellcheck=\"false\" data-topic-id=\"{topicId}\">{topicTitle}</h2>");
        builder.AppendLine($"      <p class=\"archive-topic__count\">{topic.Articles.Count} title{(topic.Articles.Count == 1 ? string.Empty : "s")}</p>");
        builder.AppendLine("    </div>");
        builder.AppendLine("  </header>");
        builder.AppendLine("  <div class=\"archive-topic__articles\">");

        if (topic.Articles.Count == 0)
        {
            builder.AppendLine("    <div class=\"archive-topic__empty\">Drop a title here or add a new topic.</div>");
        }

        foreach (var article in topic.Articles)
        {
            builder.AppendLine(BuildSavedArticleCard(article, topic.Id, copiedArticleIds.Contains(article.Id)));
        }

        builder.AppendLine("  </div>");
        builder.AppendLine("</section>");
        return builder.ToString();
    }

    private static string BuildSavedArticleCard(ArticleArchiveEntry entry, string topicId, bool isCopied)
    {
        var savedAt = entry.CapturedAt is null
            ? "Saved time unavailable"
            : $"Saved {entry.CapturedAt.Value.LocalDateTime:yyyy-MM-dd HH:mm}";
        var copyButtonText = isCopied ? "Copied" : "Copy to Articles.md";
        var copyButtonClass = isCopied ? "button button--secondary button--selected" : "button button--secondary";
        var copyButtonDisabled = isCopied ? " disabled" : string.Empty;
        var copyButtonAria = isCopied ? " aria-pressed=\"true\"" : " aria-pressed=\"false\"";

        var builder = new StringBuilder();
        builder.AppendLine($"<article class=\"archive-card{(isCopied ? " archive-card--copied" : string.Empty)}\" data-article-id=\"{HtmlAttributeEncode(entry.Id)}\" data-title=\"{HtmlAttributeEncode(entry.DisplayTitle)}\" data-topic-id=\"{HtmlAttributeEncode(topicId)}\" data-topic-title=\"{HtmlAttributeEncode(entry.TopicTitle)}\">");
        builder.AppendLine("  <div class=\"archive-card__row\">");
        builder.AppendLine("    <button type=\"button\" class=\"archive-card__drag-handle\" aria-label=\"Drag article title\">⋮⋮</button>");
        builder.AppendLine("    <div class=\"archive-card__title-group\">");
        builder.AppendLine($"      <h3 class=\"archive-card__title\">{HtmlEncode(entry.DisplayTitle)}</h3>");
        builder.AppendLine($"      <div class=\"archive-card__meta\">{HtmlEncode(savedAt)}</div>");
        builder.AppendLine("    </div>");
        builder.AppendLine("    <div class=\"archive-card__actions\">");
        builder.AppendLine($"      <button type=\"button\" class=\"button button--primary\" onclick='invoke(\"view\", {JsString(entry.Id)})'>View</button>");
        builder.AppendLine($"      <button type=\"button\" class=\"{copyButtonClass}\" onclick='copyMarkdown(this, {JsString(entry.Id)})'{copyButtonDisabled}{copyButtonAria}>{copyButtonText}</button>");
        builder.AppendLine($"      <button type=\"button\" class=\"button button--danger\" onclick='invoke(\"delete\", {JsString(entry.Id)})'>Delete</button>");
        builder.AppendLine("    </div>");
        builder.AppendLine("  </div>");
        builder.AppendLine("  <div class=\"saved-article__content\">");
        builder.AppendLine(entry.RawContent);
        builder.AppendLine("  </div>");
        builder.AppendLine("</article>");
        return builder.ToString();
    }

    private static string BuildHtmlDocument(string title, string bodyContent, string stylesheet, string? script = null)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<!DOCTYPE html>");
        builder.AppendLine("<html lang=\"en\">");
        builder.AppendLine("<head>");
        builder.AppendLine("  <meta charset=\"utf-8\" />");
        builder.AppendLine("  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />");
        builder.AppendLine($"  <title>{HtmlEncode(title)}</title>");
        builder.AppendLine("  <style>");
        builder.AppendLine(stylesheet);
        builder.AppendLine("  </style>");
        if (!string.IsNullOrWhiteSpace(script))
        {
            builder.AppendLine("  <script>");
            builder.AppendLine(script);
            builder.AppendLine("  </script>");
        }
        builder.AppendLine("</head>");
        builder.AppendLine("<body>");
        builder.AppendLine(bodyContent);
        builder.AppendLine("</body>");
        builder.AppendLine("</html>");
        return builder.ToString();
    }

    private static string HtmlEncode(string? value)
        => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string HtmlAttributeEncode(string? value)
        => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string JsString(string? value)
        => JsonSerializer.Serialize(value ?? string.Empty);

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..Math.Max(0, maxLength - 3)] + "...";

    private const string ArchiveStylesheet = """
        :root {
          color-scheme: dark;
        }

        * {
          box-sizing: border-box;
        }

        html, body {
          margin: 0;
          min-height: 100%;
        }

        body {
          background:
            radial-gradient(circle at top right, rgba(54, 63, 80, 0.55), transparent 30%),
            linear-gradient(180deg, #0e1116 0%, #0f1115 100%);
          color: #e8edf7;
          font-family: "Segoe UI", Arial, sans-serif;
        }

        .page-shell {
          width: 100%;
          padding: 0;
        }

        .archive-summary {
          display: flex;
          align-items: flex-start;
          justify-content: space-between;
          gap: 12px;
          margin-bottom: 14px;
          padding: 14px 16px;
          border-radius: 14px;
          border: 1px solid #2a2f3a;
          background: rgba(23, 26, 33, 0.95);
          box-shadow: 0 10px 24px rgba(0, 0, 0, 0.18);
        }

        .archive-summary__title {
          margin: 0;
          font-size: 20px;
          line-height: 1.15;
          color: #5280DA;
        }

        .archive-summary__subtitle {
          margin: 6px 0 0;
          color: #aab2c0;
          font-size: 12px;
          line-height: 1.45;
        }

        .archive-summary__status {
          margin: 4px 0 0;
          color: #d8deea;
          font-size: 12px;
          line-height: 1.45;
        }

        .archive-summary__actions {
          display: flex;
          align-items: center;
          gap: 10px;
          flex-shrink: 0;
        }

        .archive-list {
          display: grid;
          gap: 16px;
        }

        .archive-topic {
          border: 1px solid #2a2f3a;
          border-radius: 18px;
          background: #171a21;
          box-shadow: 0 12px 28px rgba(0, 0, 0, 0.18);
          overflow: hidden;
        }

        .archive-topic.is-drop-target {
          border-color: rgba(82, 128, 218, 0.9);
        }

        .archive-topic__header {
          display: flex;
          align-items: flex-start;
          justify-content: space-between;
          gap: 12px;
          padding: 16px 18px 12px;
          border-bottom: 1px solid rgba(42, 47, 58, 0.8);
          background: rgba(16, 19, 26, 0.7);
        }

        .archive-topic__heading-group {
          min-width: 0;
        }

        .archive-topic__heading {
          margin: 0;
          outline: none;
          font-size: 19px;
          line-height: 1.2;
          color: #5280DA;
          cursor: text;
        }

        .archive-topic__heading:focus {
          box-shadow: inset 0 -2px 0 #5280DA;
        }

        .archive-topic__count {
          margin: 4px 0 0;
          color: #aab2c0;
          font-size: 12px;
        }

        .archive-topic__articles {
          padding: 12px 14px 14px;
          display: grid;
          gap: 10px;
        }

        .archive-topic__empty {
          padding: 16px;
          border: 1px dashed rgba(82, 128, 218, 0.28);
          border-radius: 14px;
          color: #aab2c0;
          font-size: 12px;
          background: rgba(16, 19, 26, 0.28);
        }

        .archive-card {
          border: 1px solid #2a2f3a;
          border-radius: 16px;
          background: #10131a;
          transition: transform 0.15s ease, border-color 0.15s ease, background-color 0.15s ease;
        }

        .archive-card.is-dragging {
          opacity: 0.55;
          transform: scale(0.995);
        }

        .archive-card.is-drop-target {
          border-color: rgba(82, 128, 218, 0.9);
          background: #171c29;
        }

        .archive-card__row {
          display: flex;
          align-items: center;
          gap: 12px;
          padding: 14px 14px 14px 12px;
        }

        .archive-card__drag-handle {
          width: 34px;
          height: 34px;
          border: 0;
          border-radius: 10px;
          background: #20252e;
          color: #d8deea;
          font-size: 16px;
          cursor: grab;
          flex-shrink: 0;
        }

        .archive-card__drag-handle:active {
          cursor: grabbing;
        }

        .archive-card__title-group {
          min-width: 0;
          flex: 1;
        }

        .archive-card__title {
          margin: 0;
          font-size: 18px;
          line-height: 1.25;
          color: #f0f4fb;
        }

        .archive-card__meta {
          margin-top: 4px;
          color: #aab2c0;
          font-size: 12px;
        }

        .archive-card__actions {
          display: flex;
          gap: 10px;
          flex-shrink: 0;
          flex-wrap: wrap;
          justify-content: flex-end;
        }

        .saved-article__content {
          display: none;
        }

        .button {
          min-width: 84px;
          height: 34px;
          padding: 0 14px;
          border: 0;
          border-radius: 10px;
          cursor: pointer;
          font: inherit;
          font-size: 12px;
          font-weight: 700;
          transition: transform 0.15s ease, filter 0.15s ease;
        }

        .button:hover {
          transform: translateY(-1px);
          filter: brightness(1.06);
        }

        .button--primary {
          background: #293b5a;
          color: #f0f4fb;
        }

        .button--secondary {
          background: #20252e;
          color: #d8deea;
        }

        .button--secondary.button--selected {
          background: #1f4f38;
          color: #e2f6ea;
          cursor: default;
        }

        .button--secondary:disabled {
          opacity: 0.95;
        }

        .button--danger {
          background: #4a2a33;
          color: #f0e7ea;
        }
        """;

    private const string ArchiveScript = """
        let draggedArticleId = null;
        let draggedCard = null;

        function invoke(action, articleId) {
          window.chrome.webview.postMessage(JSON.stringify({
            action: action,
            articleId: articleId
          }));
        }

        function copyMarkdown(button, articleId) {
          if (!button || button.disabled) {
            return;
          }

          button.classList.add('button--selected');
          button.disabled = true;
          button.textContent = 'Copied';
          button.setAttribute('aria-pressed', 'true');
          invoke('copyMarkdown', articleId);
        }

        function addTopic() {
          const archiveList = document.getElementById('archive-list');
          const topicId = createTopicId();
          const topic = createTopicElement(topicId, 'New topic');
          archiveList.appendChild(topic);
          attachTopicHandlers(topic);
          syncTopicEmptyState();
          updateTopicCounts();
          focusTopicHeading(topic);
          postArchiveState();
        }

        function createTopicId() {
          if (window.crypto && typeof window.crypto.randomUUID === 'function') {
            return window.crypto.randomUUID().replace(/-/g, '');
          }

          return 'topic-' + Math.random().toString(16).slice(2) + Date.now().toString(16);
        }

        function createTopicElement(topicId, title) {
          const section = document.createElement('section');
          section.className = 'archive-topic';
          section.dataset.topicId = topicId;
          section.dataset.topicTitle = title;
          section.innerHTML = `
            <header class="archive-topic__header">
              <div class="archive-topic__heading-group">
                <h2 class="archive-topic__heading" contenteditable="true" spellcheck="false" data-topic-id="${escapeHtml(topicId)}">${escapeHtml(title)}</h2>
                <p class="archive-topic__count">0 titles</p>
              </div>
            </header>
            <div class="archive-topic__articles">
              <div class="archive-topic__empty">Drop a title here or add a new topic.</div>
            </div>
          `;

          return section;
        }

        function attachTopicHandlers(topic) {
          const heading = topic.querySelector('.archive-topic__heading');
          if (heading) {
            heading.addEventListener('keydown', onTopicHeadingKeyDown);
            heading.addEventListener('blur', onTopicHeadingBlur);
            heading.addEventListener('focus', onTopicHeadingFocus);
          }

          topic.addEventListener('dragover', onTopicDragOver);
          topic.addEventListener('drop', onTopicDrop);
        }

        function attachCardHandlers(card) {
          const dragHandle = card.querySelector('.archive-card__drag-handle');
          if (dragHandle) {
            dragHandle.setAttribute('draggable', 'true');
            dragHandle.addEventListener('dragstart', onCardDragStart);
            dragHandle.addEventListener('dragend', onCardDragEnd);
          }

          card.addEventListener('dragover', onCardDragOver);
          card.addEventListener('dragleave', onCardDragLeave);
          card.addEventListener('drop', onCardDrop);
        }

        function onCardDragStart(event) {
          const card = event.currentTarget.closest('.archive-card');
          if (!card) {
            return;
          }

          draggedArticleId = card.dataset.articleId;
          draggedCard = card;
          card.classList.add('is-dragging');
          event.dataTransfer.effectAllowed = 'move';
          event.dataTransfer.setData('text/plain', draggedArticleId);
        }

        function onCardDragEnd() {
          clearDropTarget();
          if (draggedCard) {
            draggedCard.classList.remove('is-dragging');
          }

          draggedArticleId = null;
          draggedCard = null;
        }

        function onCardDragOver(event) {
          if (!draggedCard) {
            return;
          }

          event.preventDefault();
          clearDropTarget();
          event.currentTarget.classList.add('is-drop-target');
        }

        function onCardDragLeave(event) {
          event.currentTarget.classList.remove('is-drop-target');
        }

        function onCardDrop(event) {
          if (!draggedCard) {
            return;
          }

          event.preventDefault();
          event.stopPropagation();

          const targetCard = event.currentTarget.closest('.archive-card');
          if (!targetCard || targetCard === draggedCard) {
            return;
          }

          const rect = targetCard.getBoundingClientRect();
          const before = event.clientY < rect.top + rect.height / 2;
          const targetParent = targetCard.parentElement;
          if (!targetParent) {
            return;
          }

          if (before) {
            targetParent.insertBefore(draggedCard, targetCard);
          } else {
            targetParent.insertBefore(draggedCard, targetCard.nextElementSibling);
          }

          syncTopicEmptyState();
          updateTopicCounts();
          postArchiveState();
        }

        function onTopicDragOver(event) {
          if (!draggedCard) {
            return;
          }

          event.preventDefault();
          clearDropTarget();
          event.currentTarget.classList.add('is-drop-target');
        }

        function onTopicDrop(event) {
          if (!draggedCard) {
            return;
          }

          event.preventDefault();
          event.stopPropagation();

          const topic = event.currentTarget.closest('.archive-topic');
          if (!topic) {
            return;
          }

          const articles = topic.querySelector('.archive-topic__articles');
          if (!articles) {
            return;
          }

          articles.appendChild(draggedCard);
          syncTopicEmptyState();
          updateTopicCounts();
          postArchiveState();
        }

        function onTopicHeadingFocus(event) {
          event.currentTarget.dataset.originalText = event.currentTarget.textContent || '';
        }

        function onTopicHeadingKeyDown(event) {
          if (event.key === 'Enter') {
            event.preventDefault();
            event.currentTarget.blur();
          }
        }

        function onTopicHeadingBlur(event) {
          const heading = event.currentTarget;
          const topic = heading.closest('.archive-topic');
          if (!topic) {
            return;
          }

          const text = normalizeTopicTitle(heading.textContent || '');
          heading.textContent = text;
          topic.dataset.topicTitle = text;
          syncTopicEmptyState();
          updateTopicCounts();
          postArchiveState();
        }

        function postArchiveState() {
          const topics = Array.from(document.querySelectorAll('.archive-topic')).map(topic => ({
            topicId: topic.dataset.topicId || '',
            title: topic.querySelector('.archive-topic__heading')?.textContent?.trim() || 'Untitled topic',
            articleIds: Array.from(topic.querySelectorAll('.archive-card')).map(card => card.dataset.articleId || '').filter(Boolean)
          }));

          window.chrome.webview.postMessage(JSON.stringify({
            action: 'archiveStateChanged',
            topics: topics
          }));
        }

        function syncTopicEmptyState() {
          document.querySelectorAll('.archive-topic').forEach(topic => {
            const articles = topic.querySelector('.archive-topic__articles');
            if (!articles) {
              return;
            }

            const empty = articles.querySelector('.archive-topic__empty');
            const hasCards = !!articles.querySelector('.archive-card');
            if (hasCards && empty) {
              empty.remove();
            }

            if (!hasCards && !empty) {
              const placeholder = document.createElement('div');
              placeholder.className = 'archive-topic__empty';
              placeholder.textContent = 'Drop a title here or add a new topic.';
              articles.appendChild(placeholder);
            }
          });
        }

        function updateTopicCounts() {
          document.querySelectorAll('.archive-topic').forEach(topic => {
            const count = topic.querySelectorAll('.archive-card').length;
            const countElement = topic.querySelector('.archive-topic__count');
            if (countElement) {
              countElement.textContent = `${count} title${count === 1 ? '' : 's'}`;
            }
          });
        }

        function clearDropTarget() {
          document.querySelectorAll('.archive-card.is-drop-target').forEach(card => card.classList.remove('is-drop-target'));
          document.querySelectorAll('.archive-topic.is-drop-target').forEach(topic => topic.classList.remove('is-drop-target'));
        }

        function focusTopicHeading(topic) {
          const heading = topic.querySelector('.archive-topic__heading');
          if (!heading) {
            return;
          }

          const range = document.createRange();
          range.selectNodeContents(heading);
          const selection = window.getSelection();
          selection.removeAllRanges();
          selection.addRange(range);
          heading.focus();
        }

        function normalizeTopicTitle(value) {
          const normalized = value.replace(/\s+/g, ' ').trim();
          return normalized.length > 0 ? normalized : '__UNTITLED_TOPIC__';
        }

        function escapeHtml(value) {
          return value
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
        }

        document.addEventListener('DOMContentLoaded', () => {
          document.querySelectorAll('.archive-topic').forEach(attachTopicHandlers);
          document.querySelectorAll('.archive-card').forEach(attachCardHandlers);
          syncTopicEmptyState();
          updateTopicCounts();
        });
        """;

    private const string ReaderStylesheet = """
        :root {
          color-scheme: dark;
        }

        * {
          box-sizing: border-box;
        }

        html, body {
          margin: 0;
          min-height: 100%;
        }

        body {
          background:
            radial-gradient(circle at top left, rgba(58, 66, 81, 0.35), transparent 26%),
            linear-gradient(180deg, #0e1116 0%, #0f1115 100%);
          color: #e8edf7;
          font-family: "Segoe UI", Arial, sans-serif;
        }

        .reader-shell {
          width: 100%;
          max-width: none;
          margin: 0;
          padding: 0;
        }

        .saved-article,
        .article-empty {
          border: 1px solid #2a2f3a;
          border-radius: 18px;
          background: #171a21;
          box-shadow: 0 16px 32px rgba(0, 0, 0, 0.24);
        }

        .saved-article {
          padding: 14px 16px 16px;
          margin: 0;
        }

        .saved-article > header {
          margin-bottom: 6px;
        }

        .saved-article h1 {
          margin: 0 0 4px;
          font-size: 27px;
          line-height: 1.15;
          color: #5280DA;
        }

        .saved-article__section + .saved-article__section {
          margin-top: 10px;
        }

        .saved-article__section h2 {
          margin: 0 0 3px;
          font-size: 19px;
          line-height: 1.25;
          color: #5280DA;
        }

        .saved-article h3,
        .saved-article h4,
        .saved-article h5,
        .saved-article h6 {
          margin: 0 0 8px;
          color: #5280DA;
        }

        .saved-article__section {
          padding-top: 0;
        }

        .saved-article__section p {
          margin: 0 0 6px;
          font-size: 16px;
          line-height: 1.6;
          white-space: pre-wrap;
        }

        .saved-article__section p:last-child {
          margin-bottom: 0;
        }

        .blog_entry__key-points-item-list {
          margin: 8px 0 8px 16px;
          padding: 0;
        }

        .blog_entry__key-points-item-list li {
          margin: 0 0 6px;
          font-size: 15px;
          line-height: 1.55;
        }

        .article-empty {
          padding: 28px;
          color: #aab2c0;
        }

        .article-empty h2 {
          margin: 0 0 8px;
          color: #f0f4fb;
        }

        .article-empty p {
          margin: 0;
        }
        """;
}
