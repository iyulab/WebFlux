using WebFlux.Core.Interfaces;
using WebFlux.Core.Models;

namespace WebFlux.Core.Options;

/// <summary>
/// 웹 콘텐츠 추출 옵션
/// 청킹 없는 경량 텍스트 추출 API를 위한 설정
/// </summary>
public class ExtractOptions : IValidatable
{
    #region 크롤링 설정

    /// <summary>
    /// JavaScript 렌더링 사용 여부. SPA, 동적 콘텐츠 페이지에 사용.
    /// <b>WebFlux.Playwright 패키지가 필요하다.</b>
    /// </summary>
    public bool UseDynamicRendering { get; set; }

    /// <summary>
    /// 동적 렌더링 시 대기할 CSS 선택자
    /// 예: "article.content", "#main-content"
    /// </summary>
    public string? WaitForSelector { get; set; }

    /// <summary>
    /// 요청 타임아웃 (초)
    /// </summary>
    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// User-Agent 헤더
    /// </summary>
    public string UserAgent { get; set; } = WebFlux.Core.Utilities.WebFluxUserAgent.Default;

    /// <summary>
    /// 추가 HTTP 헤더
    /// </summary>
    public Dictionary<string, string> CustomHeaders { get; set; } = new();

    /// <summary>
    /// Whether to consult the site's robots.txt before fetching. Defaults to <c>true</c>, matching
    /// <see cref="CrawlOptions.RespectRobotsTxt"/>.
    /// </summary>
    /// <remarks>
    /// Whether a user-directed fetch of a single page should obey a file written for bulk crawlers
    /// is a policy call, so it is the caller's to make. The default does not change the posture:
    /// robots.txt is respected unless you say otherwise.
    /// </remarks>
    public bool RespectRobotsTxt { get; set; } = true;

    #endregion

    #region 캐싱 설정

    /// <summary>
    /// 캐시 사용 여부. 캐시는 컨테이너에 <see cref="Interfaces.ICacheService"/> 구현이 등록돼 있을 때만 동작한다 —
    /// <c>AddWebFlux()</c> 는 구현을 등록하지 않으므로, 등록하지 않은 구성에서 이 값은 효과가 없다.
    /// </summary>
    public bool UseCache { get; set; } = true;

    /// <summary>
    /// 캐시 만료 시간 (분)
    /// </summary>
    public int CacheExpirationMinutes { get; set; } = 60;

    /// <summary>
    /// 캐시 무시하고 강제 새로고침
    /// </summary>
    public bool ForceRefresh { get; set; }

    #endregion

    #region 추출 설정

    /// <summary>
    /// 출력 포맷
    /// </summary>
    public OutputFormat Format { get; set; } = OutputFormat.Markdown;

    /// <summary>
    /// Whether <see cref="Core.Models.ExtractedContent.MainContent"/> is the text-density-filtered page (default true: the
    /// densest content region, like <see cref="Core.Models.ExtractedContent.FitMarkdown"/>). False makes
    /// <see cref="Core.Models.ExtractedContent.MainContent"/> and <see cref="Core.Models.ExtractedContent.Text"/> the cleaned
    /// page before that filter (<see cref="Core.Models.ExtractedContent.RawMarkdown"/>); headings and image URLs still come
    /// from the filtered page: page-level navigation, headers, footers,
    /// ads and hidden elements are still removed by the HTML cleaner; for the untouched page use <see cref="OutputFormat.Html"/>.
    /// </summary>
    public bool RemoveBoilerplate { get; set; } = true;

    /// <summary>
    /// 메타데이터 포함 여부
    /// </summary>
    public bool IncludeMetadata { get; set; } = true;

    /// <summary>
    /// 이미지 URL 포함 여부
    /// </summary>
    public bool IncludeImages { get; set; }

    /// <summary>
    /// 최대 텍스트 길이 (null이면 제한 없음)
    /// LLM 토큰 최적화를 위해 설정
    /// </summary>
    public int? MaxTextLength { get; set; }

    /// <summary>
    /// Where in <see cref="ExtractedContent.MainContent"/> the returned window starts (default 0). With
    /// <see cref="MaxTextLength"/> the result holds the characters [Offset, Offset + MaxTextLength); pass the previous
    /// result's <see cref="ExtractedContent.NextOffset"/> to read on. Must not be negative.
    /// </summary>
    public int Offset { get; set; }

    /// <summary>
    /// What to do when the request is redirected to a different host. <see cref="CrossHostRedirectPolicy.Follow"/>
    /// (default) extracts the final page and names it in <see cref="ExtractedContent.FinalUrl"/>;
    /// <see cref="CrossHostRedirectPolicy.Report"/> does not extract it and throws a <see cref="Core.Models.WebExtractionException"/>
    /// with <see cref="Core.Models.ExtractErrorCodes.RedirectedToOtherHost"/> and the final URL, so the caller decides
    /// whether to read that host. The redirect itself is still followed by the HTTP client; only the content is withheld.
    /// </summary>
    public CrossHostRedirectPolicy CrossHostRedirect { get; set; } = CrossHostRedirectPolicy.Follow;

    #endregion

    #region 품질 평가 설정

    /// <summary>
    /// 콘텐츠 품질 평가 수행 여부
    /// </summary>
    public bool EvaluateQuality { get; set; } = true;

    #endregion

    #region 재시도 설정

    /// <summary>
    /// 최대 재시도 횟수
    /// </summary>
    public int MaxRetries { get; set; } = 2;

    #endregion

    #region 배치 처리 설정

    /// <summary>
    /// 최대 병렬 처리 수
    /// </summary>
    public int MaxConcurrency { get; set; } = 5;

    /// <summary>
    /// 도메인별 Rate Limiting 적용 여부
    /// </summary>
    public bool EnableDomainRateLimiting { get; set; } = true;

    /// <summary>
    /// 같은 도메인 요청 간 최소 간격 (밀리초, 기본값: 1000). 배치 추출(<c>ExtractBatchAsync</c>·<c>ExtractBatchStreamAsync</c>)이
    /// <see cref="EnableDomainRateLimiting"/> 일 때 도메인 rate limiter 에 넘긴다. robots.txt <c>Crawl-delay</c> 처럼 도메인에
    /// 명시된 한도보다 짧게 만들지는 못한다. 0.19.0 전에는 검증만 되고 limiter 는 고정 1 초였다.
    /// </summary>
    public int DomainMinIntervalMs { get; set; } = 1000;

    #endregion

    /// <summary>
    /// 기본 옵션 생성
    /// </summary>
    public static ExtractOptions Default => new();

    /// <summary>
    /// 빠른 추출을 위한 옵션 (캐시 사용, 정적 렌더링)
    /// </summary>
    public static ExtractOptions Fast => new()
    {
        UseDynamicRendering = false,
        UseCache = true,
        TimeoutSeconds = 10,
        EvaluateQuality = false,
        MaxRetries = 1
    };

    /// <summary>
    /// 고품질 추출을 위한 옵션 (동적 렌더링, 품질 평가)
    /// </summary>
    public static ExtractOptions HighQuality => new()
    {
        UseDynamicRendering = true,
        UseCache = true,
        TimeoutSeconds = 30,
        EvaluateQuality = true,
        RemoveBoilerplate = true,
        IncludeMetadata = true,
        MaxRetries = 3
    };

    /// <inheritdoc />
    public ValidationResult Validate()
    {
        var errors = new List<string>();

        if (TimeoutSeconds <= 0)
            errors.Add("TimeoutSeconds must be greater than 0");

        if (MaxConcurrency <= 0)
            errors.Add("MaxConcurrency must be greater than 0");

        if (MaxRetries < 0)
            errors.Add("MaxRetries must be greater than or equal to 0");

        if (CacheExpirationMinutes <= 0)
            errors.Add("CacheExpirationMinutes must be greater than 0");

        if (DomainMinIntervalMs < 0)
            errors.Add("DomainMinIntervalMs must be greater than or equal to 0");

        if (MaxTextLength is < 1)
            errors.Add("MaxTextLength must be greater than 0 when set");

        if (Offset < 0)
            errors.Add("Offset must be greater than or equal to 0");

        return new ValidationResult
        {
            IsValid = errors.Count == 0,
            Errors = errors
        };
    }
}

/// <summary>
/// What an extraction does when the request ends on a different host than the one asked for.
/// </summary>
public enum CrossHostRedirectPolicy
{
    /// <summary>Extract the page the redirect ended on; <see cref="Core.Models.ExtractedContent.FinalUrl"/> names it.</summary>
    Follow,

    /// <summary>Do not extract it: throw <see cref="Core.Models.ExtractErrorCodes.RedirectedToOtherHost"/> with the final URL.</summary>
    Report
}

/// <summary>
/// 출력 포맷 열거형
/// </summary>
public enum OutputFormat
{
    /// <summary>
    /// Markdown 포맷 (LLM 최적화, 토큰 절감)
    /// </summary>
    Markdown,

    /// <summary>
    /// HTML 포맷 (구조 보존)
    /// </summary>
    Html,

    /// <summary>
    /// 순수 텍스트 (최소 토큰)
    /// </summary>
    PlainText
}
