using Scalar.AspNetCore;                 
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();         
}

app.UseHttpsRedirection();

// ---------- 模拟数据（第 1 周用内存数据，第 3 周换 EF Core） ----------
var tickets = new List<Ticket>
{
    new(1, "空压机异响", "EQ-001", "Open", DateTime.UtcNow.AddHours(-5)),
    new(2, "传送带跑偏", "EQ-007", "InProgress", DateTime.UtcNow.AddHours(-26)),
    new(3, "叉车电池告警", "EQ-012", "Closed", DateTime.UtcNow.AddHours(-50)),
};
var nextId = 4;

// 1) 列表：支持按状态筛选（为第 2 周的分页筛选做铺垫）
app.MapGet("/api/tickets", (string? status) =>
    string.IsNullOrWhiteSpace(status)
        ? Results.Ok(tickets)
        : Results.Ok(tickets.Where(t => t.Status.Equals(status, StringComparison.OrdinalIgnoreCase))))
   .WithName("ListTickets");

// 2) 详情：找不到返回 404（第 2 周会改成统一 ProblemDetails）
app.MapGet("/api/tickets/{id:int}", (int id) =>
{
    var ticket = tickets.FirstOrDefault(t => t.Id == id);
    return ticket is null ? Results.NotFound(new { message = $"工单 {id} 不存在" }) : Results.Ok(ticket);
})
   .WithName("GetTicketById");

// 3) 创建：返回 201 + Location 头
app.MapPost("/api/tickets", (CreateTicketRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.Title))
    {
        return Results.BadRequest(new { message = "Title 不能为空" });
    }

    var ticket = new Ticket(nextId++, request.Title.Trim(), request.Device, "Open", DateTime.UtcNow);
    tickets.Add(ticket);
    return Results.Created($"/api/tickets/{ticket.Id}", ticket);
})
   .WithName("CreateTicket");

app.Run();

// ---------- 模型 ----------
record Ticket(int Id, string Title, string Device, string Status, DateTime CreatedAt);
record CreateTicketRequest(string Title, string Device);