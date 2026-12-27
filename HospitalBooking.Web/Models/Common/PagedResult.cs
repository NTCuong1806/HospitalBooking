namespace HospitalBooking.Web.Models.Common;

public class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalCount { get; init; }
    public int TotalPages => PageSize <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling((double)TotalCount / PageSize));
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;
}

public class ServiceResult
{
    public bool Succeeded { get; init; }
    public string? ErrorMessage { get; init; }
    public string? SuccessMessage { get; init; }

    public static ServiceResult Ok(string? message = null) => new() { Succeeded = true, SuccessMessage = message };
    public static ServiceResult Fail(string error) => new() { Succeeded = false, ErrorMessage = error };
}

public class ServiceResult<T> : ServiceResult
{
    public T? Data { get; init; }

    public static ServiceResult<T> Ok(T data, string? message = null) => new() { Succeeded = true, Data = data, SuccessMessage = message };
    public new static ServiceResult<T> Fail(string error) => new() { Succeeded = false, ErrorMessage = error };
}
