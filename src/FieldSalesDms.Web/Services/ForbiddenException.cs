using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FieldSalesDms.Web.Services;

/// <summary>Service báo người dùng không có quyền làm việc này.</summary>
public sealed class ForbiddenException(string message) : Exception(message);

/// <summary>Mọi trang: ForbiddenException thành "không có quyền" thay vì lỗi máy chủ.</summary>
public sealed class ForbiddenExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not ForbiddenException) return;
        context.Result = new ForbidResult();
        context.ExceptionHandled = true;
    }
}

/// <summary>Mọi trang: ghi vào tháng đã chốt sổ (BR-75) thành câu báo tiếng Việt (409) thay vì lỗi máy chủ. Service nên báo sớm hơn bằng IPeriodLock.</summary>
public sealed class MonthLockedExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not Domain.MonthLockedException e) return;
        context.Result = new ContentResult { StatusCode = StatusCodes.Status409Conflict, Content = e.Message, ContentType = "text/plain; charset=utf-8" };
        context.ExceptionHandled = true;
    }
}
