using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class AdminWithdrawalService(AppDbContext db)
{
    public async Task<AdminWithdrawalPage> ListAsync(AdminWithdrawalQuery input,CancellationToken ct)
    {
        DriverWithdrawalStatus? status=null;
        if(input.Page is <1 or >1000000||input.PageSize is <1 or >50||(input.Search?.Length??0)>100)
            throw Invalid();
        if(!string.IsNullOrEmpty(input.Status)){
            if(!Enum.TryParse<DriverWithdrawalStatus>(input.Status,false,out var parsed)||!Enum.IsDefined(parsed)||parsed.ToString()!=input.Status)throw Invalid();
            status=parsed;
        }
        var query=from request in db.DriverWithdrawals.AsNoTracking()
                  join driver in db.DriverProfiles.AsNoTracking() on request.DriverId equals driver.Id
                  select new {Request=request,DriverName=driver.FullName??"Tài xế YMo",driver.PhoneNumber};
        if(status is {} selected)query=query.Where(x=>x.Request.Status==selected);
        var search=input.Search?.Trim();
        if(!string.IsNullOrEmpty(search)){
            var lower=search.ToLowerInvariant();var isId=Guid.TryParse(search,out var id);
            query=query.Where(x=>x.DriverName.ToLower().Contains(lower)||(x.PhoneNumber!=null&&x.PhoneNumber.Contains(search))||isId&&x.Request.Id==id);
        }
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var count=await query.CountAsync(ct);
        var rows=await query.OrderByDescending(x=>x.Request.CreatedAt).ThenByDescending(x=>x.Request.Id)
            .Skip((input.Page-1)*input.PageSize).Take(input.PageSize).ToListAsync(ct);
        var items=rows.Select(x=>new AdminWithdrawalRow(x.Request.Id,x.Request.DriverId,x.DriverName,x.PhoneNumber,
            x.Request.Amount.ToString("0",CultureInfo.InvariantCulture),x.Request.Status.ToString(),x.Request.TransferReference,x.Request.Note,
            x.Request.CreatedAt,x.Request.UpdatedAt,x.Request.CompletedAt)).ToArray();
        await tx.CommitAsync(ct);return new(items,input.Page,input.PageSize,count);
    }
    private static BusinessException Invalid()=>new("WITHDRAWAL_FILTER_INVALID","Bộ lọc yêu cầu rút tiền không hợp lệ.",400);
}
