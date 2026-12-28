namespace WebFlux.Core.Models;

/// <summary>
/// 크롤링된 웹 콘텐츠 모델
/// </summary>
public class WebContent
{
    /// <summary>웹 페이지 URL</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>콘텐츠 내용</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>추출된 텍스트 내용</summary>
    public string? Text { get; set; }

    /// <summary>콘텐츠 타입</summary>
    public string ContentType { get; set; } = "text/html";

    /// <summary>이미지 정보 목록</summary>
    public List<ImageInfo>? Images { get; set; }

    /// <summary>메타데이터</summary>
    public WebContentMetadata? Metadata { get; set; }

    /// <summary>크롤링 시간</summary>
    public DateTimeOffset CrawledAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>HTTP 상태 코드</summary>
    public int StatusCode { get; set; } = 200;
}

/// <summary>
/// 추출된 콘텐츠 모델
/// </summary>
public class ExtractedContent
{
    /// <summary>추출된 텍스트</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>주요 콘텐츠</summary>
    public string MainContent { get; set; } = string.Empty;

    /// <summary>소스 URL</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>제목</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>헤딩 구조</summary>
    public List<string> Headings { get; set; } = new();

    /// <summary>이미지 URL 목록</summary>
    public List<string> ImageUrls { get; set; } = new();

    /// <summary>
    /// 풍부한 메타데이터 (HTML + AI 융합)
    /// 기본 메타데이터 + AI 추출 메타데이터 통합
    /// </summary>
    public EnrichedMetadata? Metadata { get; set; }

    /// <summary>원본 URL</summary>
    public string OriginalUrl { get; set; } = string.Empty;

    /// <summary>원본 콘텐츠 타입</summary>
    public string OriginalContentType { get; set; } = string.Empty;

    /// <summary>추출 방법</summary>
    public string ExtractionMethod { get; set; } = string.Empty;

    /// <summary>추출 시간</summary>
    public DateTimeOffset ExtractionTimestamp { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>처리 시간 (밀리초)</summary>
    public int ProcessingTimeMs { get; set; }

    /// <summary>원본 HTML (DOM 구조 기반 청킹에 필요)</summary>
    public string? OriginalHtml { get; set; }

    /// <summary>
    /// 소스 URL (Url 속성의 별칭, IEnrichedChunk 호환)
    /// </summary>
    public string SourceUrl
    {
        get => Url;
        set => Url = value;
    }

    /// <summary>AI 생성 요약 (선택적)</summary>
    public string? AiSummary { get; set; }

    // 통계 정보 (EnrichedMetadata에서 별도 관리하지 않는 추출 관련 메트릭)
    /// <summary>단어 수</summary>
    public int WordCount { get; set; }

    /// <summary>문자 수</summary>
    public int CharacterCount { get; set; }

    /// <summary>읽기 시간 (분)</summary>
    public double ReadingTimeMinutes { get; set; }

    /// <summary>
    /// HTML→Markdown 직접 변환 결과 (구조 완전 보존)
    /// HtmlContentCleaner 적용 후 ReverseMarkdown 변환
    /// </summary>
    public string? RawMarkdown { get; set; }

    /// <summary>
    /// 보일러플레이트 제거 후 핵심 콘텐츠 Markdown
    /// TextDensityFilter 적용 후 변환 결과. 본문을 담은 상자가 뚜렷한 페이지는 제목과 본문만 담는다(나머지는 <see cref="RawMarkdown"/>)
    /// </summary>
    public string? FitMarkdown { get; set; }

    /// <summary>
    /// 콘텐츠 품질 정보
    /// 콘텐츠 필터링 및 우선순위 결정에 사용
    /// </summary>
    public ContentQualityInfo? Quality { get; set; }

    /// <summary>
    /// 캐시에서 로드되었는지 여부
    /// </summary>
    /// <summary>
    /// Returns the best available content by checking each field in order of richness.
    /// Skips null and empty/whitespace-only values, unlike null-coalescing chains
    /// which stop at empty strings from non-nullable properties.
    /// </summary>
    public string? GetBestContent() =>
        !string.IsNullOrWhiteSpace(FitMarkdown) ? FitMarkdown :
        !string.IsNullOrWhiteSpace(RawMarkdown) ? RawMarkdown :
        !string.IsNullOrWhiteSpace(MainContent) ? MainContent :
        !string.IsNullOrWhiteSpace(Text) ? Text : null;

    public bool FromCache { get; set; }

    /// <summary>
    /// The URL the content came from after redirects; equal to the requested URL when there was none.
    /// </summary>
    public string FinalUrl { get; set; } = string.Empty;

    /// <summary>
    /// Length of the whole <see cref="MainContent"/> before <see cref="Options.ExtractOptions.Offset"/> and
    /// <see cref="Options.ExtractOptions.MaxTextLength"/> chose the returned window.
    /// </summary>
    public int TotalLength { get; set; }

    /// <summary>
    /// True when <see cref="MainContent"/> is not the whole text: a window cut by <see cref="Options.ExtractOptions.Offset"/>
    /// or <see cref="Options.ExtractOptions.MaxTextLength"/>. Only <see cref="MainContent"/> is windowed;
    /// <see cref="Text"/>, <see cref="RawMarkdown"/> and <see cref="FitMarkdown"/> stay whole.
    /// </summary>
    public bool Truncated { get; set; }

    /// <summary>
    /// The <see cref="Options.ExtractOptions.Offset"/> that reads the text after this window; null when nothing follows.
    /// </summary>
    public int? NextOffset { get; set; }

    internal ExtractedContent ShallowCopy() => (ExtractedContent)MemberwiseClone();
}

/// <summary>
/// 구조화된 요소
/// </summary>
public class StructuredElement
{
    /// <summary>요소 유형</summary>
    public required ElementType Type { get; init; }

    /// <summary>요소 내용</summary>
    public required string Content { get; init; }

    /// <summary>요소 레벨 (헤더의 경우 h1=1, h2=2 등)</summary>
    public int? Level { get; init; }

    /// <summary>요소 속성</summary>
    public IReadOnlyDictionary<string, string> Attributes { get; init; } =
        new Dictionary<string, string>();

    /// <summary>요소 위치 (문서 내 순서)</summary>
    public int Position { get; init; }

    /// <summary>자식 요소 목록</summary>
    public IReadOnlyList<StructuredElement> Children { get; init; } =
        Array.Empty<StructuredElement>();
}

/// <summary>
/// 이미지 정보
/// </summary>
public class ImageInfo
{
    /// <summary>이미지 URL</summary>
    public string? Url { get; init; }

    /// <summary>이미지 데이터 (바이트 배열)</summary>
    public byte[]? Data { get; init; }

    /// <summary>대체 텍스트</summary>
    public string? AltText { get; init; }

    /// <summary>이미지 제목</summary>
    public string? Title { get; init; }

    /// <summary>이미지 크기 (바이트)</summary>
    public long? SizeBytes { get; init; }

    /// <summary>이미지 차원 (width x height)</summary>
    public string? Dimensions { get; init; }

    /// <summary>이미지 형식</summary>
    public string? Format { get; init; }

    /// <summary>문서 내 위치</summary>
    public int Position { get; init; }

    /// <summary>컨텍스트 정보 (주변 텍스트)</summary>
    public string? Context { get; init; }
}

/// <summary>
/// 요소 유형 열거형
/// </summary>
public enum ElementType
{
    /// <summary>헤더</summary>
    Header,
    /// <summary>문단</summary>
    Paragraph,
    /// <summary>목록</summary>
    List,
    /// <summary>목록 항목</summary>
    ListItem,
    /// <summary>표</summary>
    Table,
    /// <summary>표 행</summary>
    TableRow,
    /// <summary>표 셀</summary>
    TableCell,
    /// <summary>코드 블록</summary>
    CodeBlock,
    /// <summary>인용문</summary>
    Blockquote,
    /// <summary>구분선</summary>
    Divider,
    /// <summary>기타</summary>
    Other
}



