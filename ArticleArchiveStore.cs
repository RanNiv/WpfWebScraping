using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;

namespace WpfWebScraping;

public sealed class ArticleArchiveStore
{
    private static readonly HtmlParser HtmlParser = new();
    private static readonly string HtmlArchivePath = ArticleStoragePaths.HtmlArchivePath;

    public string HtmlFilePath => HtmlArchivePath;

    public async Task AppendAsync(ArticleContentResult article, CancellationToken cancellationToken = default)
        => await AppendAsync(article, ArticleArchiveDefaults.DefaultTopicId, cancellationToken);

    public async Task AppendAsync(
        ArticleContentResult article,
        string? targetTopicId,
        CancellationToken cancellationToken = default)
    {
        var topics = (await LoadTopicsAsync(cancellationToken)).ToList();
        var normalizedTopicId = NormalizeTopicId(targetTopicId);
        var targetTopic = topics.FirstOrDefault(topic => string.Equals(topic.Id, normalizedTopicId, StringComparison.OrdinalIgnoreCase));
        if (targetTopic is null)
        {
            targetTopic = topics.FirstOrDefault(topic => string.Equals(topic.Id, ArticleArchiveDefaults.DefaultTopicId, StringComparison.OrdinalIgnoreCase));
        }

        if (targetTopic is null)
        {
            targetTopic = new ArticleArchiveTopic
            {
                Id = ArticleArchiveDefaults.DefaultTopicId,
                Title = ArticleArchiveDefaults.DefaultTopicTitle
            };
            topics.Add(targetTopic);
        }

        targetTopic.Articles.Add(BuildEntry(article, Guid.NewGuid().ToString("N"), targetTopic.Id, targetTopic.Title));
        await RewriteTopicsAsync(topics, cancellationToken);
    }

    public async Task<IReadOnlyList<ArticleArchiveTopic>> LoadTopicsAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(HtmlArchivePath))
        {
            return CreateDefaultTopics();
        }

        var text = await File.ReadAllTextAsync(HtmlArchivePath, cancellationToken);
        return NormalizeTopics(ParseHtmlTopics(text));
    }

    public async Task<IReadOnlyList<ArticleArchiveEntry>> LoadAsync(CancellationToken cancellationToken = default)
    {
        var topics = await LoadTopicsAsync(cancellationToken);
        return topics.SelectMany(topic => topic.Articles).ToList();
    }

    public async Task<ArticleArchiveEntry?> LoadByIdAsync(string articleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(articleId))
        {
            return null;
        }

        var entries = await LoadAsync(cancellationToken);
        return entries.FirstOrDefault(entry => string.Equals(entry.Id, articleId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task RewriteAsync(IReadOnlyList<ArticleArchiveTopic> topics, CancellationToken cancellationToken = default)
    {
        await RewriteTopicsAsync(NormalizeTopics(topics), cancellationToken);
    }

    public async Task DeleteAsync(string articleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(articleId))
        {
            return;
        }

        var topics = (await LoadTopicsAsync(cancellationToken)).ToList();
        foreach (var topic in topics)
        {
            var article = topic.Articles.FirstOrDefault(item => string.Equals(item.Id, articleId, StringComparison.OrdinalIgnoreCase));
            if (article is not null)
            {
                topic.Articles.Remove(article);
                break;
            }
        }

        await RewriteTopicsAsync(topics, cancellationToken);
    }

    private static async Task RewriteTopicsAsync(IReadOnlyList<ArticleArchiveTopic> topics, CancellationToken cancellationToken)
    {
        var normalizedTopics = NormalizeTopics(topics);
        if (normalizedTopics.Count == 0)
        {
            normalizedTopics = CreateDefaultTopics();
        }

        await File.WriteAllTextAsync(HtmlArchivePath, BuildHtmlArchiveMarkup(normalizedTopics), cancellationToken);
    }

    private static IReadOnlyList<ArticleArchiveTopic> NormalizeTopics(IReadOnlyList<ArticleArchiveTopic> topics)
    {
        var normalized = new List<ArticleArchiveTopic>();
        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var topic in topics)
        {
            var topicId = string.IsNullOrWhiteSpace(topic.Id)
                ? Guid.NewGuid().ToString("N")
                : topic.Id.Trim();

            while (!usedIds.Add(topicId))
            {
                topicId = Guid.NewGuid().ToString("N");
            }

            var topicTitle = NormalizeTopicTitle(topic.Title);
            var normalizedTopic = new ArticleArchiveTopic
            {
                Id = topicId,
                Title = topicTitle
            };

            foreach (var article in topic.Articles)
            {
                normalizedTopic.Articles.Add(article with
                {
                    TopicId = topicId,
                    TopicTitle = topicTitle
                });
            }

            normalized.Add(normalizedTopic);
        }

        if (normalized.Count == 0)
        {
            normalized.Add(new ArticleArchiveTopic
            {
                Id = ArticleArchiveDefaults.DefaultTopicId,
                Title = ArticleArchiveDefaults.DefaultTopicTitle
            });
        }

        return normalized;
    }

    private static IReadOnlyList<ArticleArchiveTopic> ParseHtmlTopics(string text)
    {
        var document = HtmlParser.ParseDocument(text);
        var body = document.Body;
        if (body is null)
        {
            return CreateDefaultTopics();
        }

        var topicSections = body.QuerySelectorAll("section.archive-topic").ToList();
        if (topicSections.Count > 0)
        {
            var parsedTopics = new List<ArticleArchiveTopic>();
            foreach (var section in topicSections)
            {
                parsedTopics.Add(ParseTopicSection(section));
            }

            return parsedTopics;
        }

        var flatArticles = body.QuerySelectorAll("article.saved-article").ToList();
        if (flatArticles.Count == 0)
        {
            return CreateDefaultTopics();
        }

        var defaultTopic = new ArticleArchiveTopic
        {
            Id = ArticleArchiveDefaults.DefaultTopicId,
            Title = ArticleArchiveDefaults.DefaultTopicTitle
        };

        foreach (var article in flatArticles)
        {
            defaultTopic.Articles.Add(ParseArchiveEntry(article, defaultTopic.Id, defaultTopic.Title));
        }

        return new[] { defaultTopic };
    }

    private static ArticleArchiveTopic ParseTopicSection(IElement section)
    {
        var topicId = NormalizeTopicId(section.GetAttribute("data-topic-id"));
        var topicTitle = NormalizeTopicTitle(
            section.GetAttribute("data-topic-title")
            ?? section.QuerySelector(".archive-topic__heading")?.TextContent
            ?? ArticleArchiveDefaults.DefaultTopicTitle);

        var topic = new ArticleArchiveTopic
        {
            Id = topicId,
            Title = topicTitle
        };

        foreach (var article in section.QuerySelectorAll("article.archive-card"))
        {
            topic.Articles.Add(ParseArchiveEntry(article, topicId, topicTitle));
        }

        return topic;
    }

    private static ArticleArchiveEntry ParseArchiveEntry(IElement article, string topicId, string topicTitle)
    {
        var id = article.GetAttribute("data-article-id");
        if (string.IsNullOrWhiteSpace(id))
        {
            id = Guid.NewGuid().ToString("N");
        }

        var title = article.GetAttribute("data-title")
            ?? article.QuerySelector(".archive-card__title")?.TextContent
            ?? article.QuerySelector("header > h1")?.TextContent
            ?? "Untitled article";

        DateTimeOffset? capturedAt = null;
        var capturedText = article.GetAttribute("data-captured-at");
        if (DateTimeOffset.TryParse(capturedText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedCapturedAt))
        {
            capturedAt = parsedCapturedAt;
        }

        var sourceUrl = article.GetAttribute("data-source-url");
        var content = article.QuerySelector(".saved-article__content")?.InnerHtml
            ?? article.OuterHtml;

        return new ArticleArchiveEntry
        {
            Id = id,
            Title = NormalizeTitle(title),
            CapturedAt = capturedAt,
            SourceUrl = string.IsNullOrWhiteSpace(sourceUrl) ? null : sourceUrl,
            RawContent = content.Trim(),
            TopicId = topicId,
            TopicTitle = topicTitle
        };
    }

    private static ArticleArchiveEntry BuildEntry(ArticleContentResult article, string articleId, string topicId, string topicTitle)
    {
        var capturedAt = article.CapturedAt ?? DateTimeOffset.UtcNow;
        var title = NormalizeTitle(string.IsNullOrWhiteSpace(article.Title) ? "Untitled article" : article.Title);

        var builder = new StringBuilder();
        builder.AppendLine($"<article class=\"saved-article\" data-article-id=\"{WebUtility.HtmlEncode(articleId)}\" data-captured-at=\"{WebUtility.HtmlEncode(capturedAt.ToString("O", CultureInfo.InvariantCulture))}\" data-title=\"{WebUtility.HtmlEncode(title)}\" data-topic-id=\"{WebUtility.HtmlEncode(topicId)}\" data-topic-title=\"{WebUtility.HtmlEncode(topicTitle)}\"{(string.IsNullOrWhiteSpace(article.SourceUrl) ? string.Empty : $" data-source-url=\"{WebUtility.HtmlEncode(article.SourceUrl.Trim())}\"")}>");
        builder.AppendLine("  <header>");
        builder.AppendLine($"    <h1>{WebUtility.HtmlEncode(title)}</h1>");
        builder.AppendLine("  </header>");

        foreach (var block in article.Blocks)
        {
            var heading = NormalizeHeading(block.Heading);
            var paragraphs = block.Paragraphs
                .Select(NormalizeParagraph)
                .Where(paragraph => !string.IsNullOrWhiteSpace(paragraph))
                .ToList();
            var listItems = block.ListItems
                .Select(NormalizeParagraph)
                .Where(listItem => !string.IsNullOrWhiteSpace(listItem))
                .ToList();

            if (paragraphs.Count == 0 && listItems.Count == 0)
            {
                continue;
            }

            builder.AppendLine("  <section class=\"saved-article__section\">");
            if (!string.IsNullOrWhiteSpace(heading) &&
                !string.Equals(heading, title, StringComparison.OrdinalIgnoreCase))
            {
                builder.AppendLine($"    <h2>{WebUtility.HtmlEncode(heading)}</h2>");
            }

            foreach (var paragraph in paragraphs)
            {
                builder.AppendLine($"    <p>{WebUtility.HtmlEncode(paragraph)}</p>");
            }

            if (listItems.Count > 0)
            {
                builder.AppendLine("    <ul class=\"blog_entry__key-points-item-list\">");
                foreach (var listItem in listItems)
                {
                    builder.AppendLine($"      <li>{WebUtility.HtmlEncode(listItem)}</li>");
                }

                builder.AppendLine("    </ul>");
            }

            builder.AppendLine("  </section>");
        }

        if (!article.Blocks.Any(block =>
                block.Paragraphs.Any(paragraph => !string.IsNullOrWhiteSpace(NormalizeParagraph(paragraph)))
                || block.ListItems.Any(listItem => !string.IsNullOrWhiteSpace(NormalizeParagraph(listItem)))))
        {
            builder.AppendLine("  <section class=\"saved-article__section\">");
            builder.AppendLine("    <p>No readable article content was captured.</p>");
            builder.AppendLine("  </section>");
        }

        builder.AppendLine("</article>");

        return new ArticleArchiveEntry
        {
            Id = articleId,
            Title = title,
            CapturedAt = capturedAt,
            SourceUrl = string.IsNullOrWhiteSpace(article.SourceUrl) ? null : article.SourceUrl.Trim(),
            RawContent = builder.ToString().TrimEnd(),
            TopicId = topicId,
            TopicTitle = topicTitle
        };
    }

    private static string BuildHtmlArchiveMarkup(IReadOnlyList<ArticleArchiveTopic> topics)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<!DOCTYPE html>");
        builder.AppendLine("<html lang=\"en\">");
        builder.AppendLine("<head>");
        builder.AppendLine("  <meta charset=\"utf-8\" />");
        builder.AppendLine("  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />");
        builder.AppendLine("  <title>Articles</title>");
        builder.AppendLine("  <style>");
        builder.AppendLine(ArchiveStylesheet);
        builder.AppendLine("  </style>");
        builder.AppendLine("  <script>");
        builder.AppendLine(ArchiveScript);
        builder.AppendLine("  </script>");
        builder.AppendLine("</head>");
        builder.AppendLine("<body>");
        builder.AppendLine("  <main class=\"page-shell\">");
        builder.AppendLine("    <section class=\"archive-summary\">");
        builder.AppendLine("      <div>");
        builder.AppendLine("        <h1 class=\"archive-summary__title\">Saved Articles</h1>");
        builder.AppendLine("        <p class=\"archive-summary__subtitle\">Drag article titles to reorder them. Edit topic headings in place.</p>");
        builder.AppendLine("      </div>");
        builder.AppendLine("      <div class=\"archive-summary__actions\">");
        builder.AppendLine("        <button type=\"button\" class=\"button button--primary\" onclick=\"addTopic()\">Add topic</button>");
        builder.AppendLine("      </div>");
        builder.AppendLine("    </section>");
        builder.AppendLine("    <section class=\"archive-list\" id=\"archive-list\">");

        foreach (var topic in topics)
        {
            builder.AppendLine(BuildTopicSection(topic));
        }

        builder.AppendLine("    </section>");
        builder.AppendLine("  </main>");
        builder.AppendLine("</body>");
        builder.AppendLine("</html>");
        return builder.ToString();
    }

    private static string BuildTopicSection(ArticleArchiveTopic topic)
    {
        var builder = new StringBuilder();
        var topicId = NormalizeTopicId(topic.Id);
        var topicTitle = NormalizeTopicTitle(topic.Title);

        builder.AppendLine($"      <section class=\"archive-topic\" data-topic-id=\"{WebUtility.HtmlEncode(topicId)}\" data-topic-title=\"{WebUtility.HtmlEncode(topicTitle)}\">");
        builder.AppendLine("        <header class=\"archive-topic__header\">");
        builder.AppendLine("          <div class=\"archive-topic__heading-group\">");
        builder.AppendLine($"            <h2 class=\"archive-topic__heading\" contenteditable=\"true\" spellcheck=\"false\" data-topic-id=\"{WebUtility.HtmlEncode(topicId)}\">{WebUtility.HtmlEncode(topicTitle)}</h2>");
        builder.AppendLine($"            <p class=\"archive-topic__count\">{topic.Articles.Count} title{(topic.Articles.Count == 1 ? string.Empty : "s")}</p>");
        builder.AppendLine("          </div>");
        builder.AppendLine("        </header>");
        builder.AppendLine("        <div class=\"archive-topic__articles\">");

        if (topic.Articles.Count == 0)
        {
            builder.AppendLine("          <div class=\"archive-topic__empty\">Drop a title here or add a new topic.</div>");
        }

        for (var index = 0; index < topic.Articles.Count; index++)
        {
            var article = topic.Articles[index];
            builder.AppendLine(BuildSavedArticleCard(article, topicId));
        }

        builder.AppendLine("        </div>");
        builder.AppendLine("      </section>");
        return builder.ToString();
    }

    private static string BuildSavedArticleCard(ArticleArchiveEntry entry, string topicId)
    {
        var savedAt = entry.CapturedAt is null
            ? "Saved time unavailable"
            : $"Saved {entry.CapturedAt.Value.LocalDateTime:yyyy-MM-dd HH:mm}";

        var builder = new StringBuilder();
        builder.AppendLine($"          <article class=\"archive-card\" data-article-id=\"{WebUtility.HtmlEncode(entry.Id)}\" data-title=\"{WebUtility.HtmlEncode(entry.DisplayTitle)}\" data-topic-id=\"{WebUtility.HtmlEncode(topicId)}\" data-topic-title=\"{WebUtility.HtmlEncode(entry.TopicTitle)}\">");
        builder.AppendLine("            <div class=\"archive-card__row\">");
        builder.AppendLine("              <button type=\"button\" class=\"archive-card__drag-handle\" aria-label=\"Drag article title\">⋮⋮</button>");
        builder.AppendLine("              <div class=\"archive-card__title-group\">");
        builder.AppendLine($"                <h3 class=\"archive-card__title\">{WebUtility.HtmlEncode(entry.DisplayTitle)}</h3>");
        builder.AppendLine($"                <div class=\"archive-card__meta\">{WebUtility.HtmlEncode(savedAt)}</div>");
        builder.AppendLine("              </div>");
        builder.AppendLine("              <div class=\"archive-card__actions\">");
        builder.AppendLine($"                <button type=\"button\" class=\"button button--primary\" onclick='invoke(\"view\", {JsString(entry.Id)})'>View</button>");
        builder.AppendLine($"                <button type=\"button\" class=\"button button--danger\" onclick='invoke(\"delete\", {JsString(entry.Id)})'>Delete</button>");
        builder.AppendLine("              </div>");
        builder.AppendLine("            </div>");
        builder.AppendLine("            <div class=\"saved-article__content\">");
        builder.AppendLine(entry.RawContent);
        builder.AppendLine("            </div>");
        builder.AppendLine("          </article>");
        return builder.ToString();
    }

    private static IReadOnlyList<ArticleArchiveTopic> CreateDefaultTopics()
    {
        return new[]
        {
            new ArticleArchiveTopic
            {
                Id = ArticleArchiveDefaults.DefaultTopicId,
                Title = ArticleArchiveDefaults.DefaultTopicTitle
            }
        };
    }

    private static string NormalizeTopicId(string? value)
        => string.IsNullOrWhiteSpace(value) ? ArticleArchiveDefaults.DefaultTopicId : value.Trim();

    private static string NormalizeTopicTitle(string? value)
        => string.IsNullOrWhiteSpace(value) ? ArticleArchiveDefaults.UntitledTopicTitle : value.Trim();

    private static string NormalizeHeading(string text)
        => string.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();

    private static string NormalizeParagraph(string text)
        => string.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();

    private static string NormalizeTitle(string text)
        => string.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();

    private static string JsString(string? value)
        => System.Text.Json.JsonSerializer.Serialize(value ?? string.Empty);

    private static readonly string ArchiveStylesheet = """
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

        .button--danger {
          background: #4a2a33;
          color: #f0e7ea;
        }
        """;

    private static readonly string ArchiveScript = """
        let draggedArticleId = null;
        let draggedCard = null;

        function invoke(action, articleId) {
          window.chrome.webview.postMessage(JSON.stringify({
            action: action,
            articleId: articleId
          }));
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
        """.Replace("__UNTITLED_TOPIC__", ArticleArchiveDefaults.UntitledTopicTitle);
}
