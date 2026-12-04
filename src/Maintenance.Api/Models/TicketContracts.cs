using System.ComponentModel.DataAnnotations;

namespace Maintenance.Api.Models;

public sealed class CreateTicketRequest
{
    [Required(ErrorMessage = "Title 不能为空")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Title 长度必须在 2-100 个字符之间")]
    [RegularExpression(@"^.*\S.*$", ErrorMessage = "Title 不能为空白字符")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Device 不能为空")]
    [StringLength(50, ErrorMessage = "Device 长度不能超过 50 个字符")]
    [RegularExpression(@"^.*\S.*$", ErrorMessage = "Device 不能为空白字符")]
    public string Device { get; set; } = string.Empty;
}

public sealed class UpdateTicketRequest
{
    [Required(ErrorMessage = "Title 不能为空")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Title 长度必须在 2-100 个字符之间")]
    [RegularExpression(@"^.*\S.*$", ErrorMessage = "Title 不能为空白字符")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Device 不能为空")]
    [StringLength(50, ErrorMessage = "Device 长度不能超过 50 个字符")]
    [RegularExpression(@"^.*\S.*$", ErrorMessage = "Device 不能为空白字符")]
    public string Device { get; set; } = string.Empty;
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
