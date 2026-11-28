#nullable enable
namespace StorybookFarm.Server;

public sealed record ApiResult<T>(int StatusCode, T? Value, string? ErrorMessage)
{
    public static ApiResult<T> Success(T value) => new(200, value, null);
    public static ApiResult<T> Failure(int status, string message) => new(status, default, message);
}
