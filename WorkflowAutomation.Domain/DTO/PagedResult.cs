namespace WorkflowAutomation.Domain.DTO
{
    public class PagedResult<T>
    {
        public IReadOnlyList<T> Items { get; set; } = Array.Empty<T>();
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    }

    public class PageQuery
    {
        private int _page = 1;
        private int _pageSize = 10;
        public int Page { get => _page; set => _page = value < 1 ? 1 : value; }
        public int PageSize { get => _pageSize; set => _pageSize = Math.Clamp(value, 1, 100); }
    }

    public class RequestFilter : PageQuery
    {
        public RequestStatus? Status { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string? Name { get; set; }
        public bool Mine { get; set; }
    }

    public class UserFilter : PageQuery
    {
        public string? Search { get; set; }
        public int? DeptId { get; set; }
    }
}
