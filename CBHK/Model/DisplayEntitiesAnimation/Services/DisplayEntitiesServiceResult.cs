namespace CBHK.Model.DisplayEntitiesAnimation.Services;

/// <summary>服务操作结果：失败时给出可显示的错误文本，不通过异常控制常规失败流。</summary>
public sealed class DisplayEntitiesServiceResult
{
    public bool Success { get; init; }

    public string Error { get; init; } = string.Empty;

    public static DisplayEntitiesServiceResult Ok() => new() { Success = true };

    public static DisplayEntitiesServiceResult Fail(string error) => new() { Success = false, Error = error ?? string.Empty };
}

/// <summary>带返回值的服务操作结果。</summary>
public sealed class DisplayEntitiesServiceResult<T>
{
    public bool Success { get; init; }

    public T Value { get; init; }

    public string Error { get; init; } = string.Empty;

    public string Warning { get; init; } = string.Empty;

    public static DisplayEntitiesServiceResult<T> Ok(T value, string warning = null) => new() { Success = true, Value = value, Warning = warning ?? string.Empty };

    public static DisplayEntitiesServiceResult<T> Fail(string error) => new() { Success = false, Value = default, Error = error ?? string.Empty };
}
