using System.Net;
using System.Net.Http.Json;
using System.Text;
using OpsDesk.Api.Contracts;
using OpsDesk.Api.Data;
using Xunit;

namespace OpsDesk.Tests;

/// <summary>
/// Week20 CSV 导出契约：GET /api/exports/tickets.csv（Admin）。
/// 覆盖 401/403、表头、行数/排序、过滤、CSV 转义与 PAD 高优先级清单兼容性；
/// 同时验证 OpenAPI/Scalar 文档可用（含 Bearer 安全方案）。
/// </summary>
public sealed class ExportTests
{
    private const string ExpectedHeader =
        "ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired";

    [Fact]
    public async Task Export_WithoutToken_Returns401ProblemWithWwwAuthenticate()
    {
        using var factory = new PrototypeApiFactory();
        using var client = TestAuth.CreateAnonymousClient(factory);

        var response = await client.GetAsync("/api/exports/tickets.csv");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString());
        Assert.Contains("unauthorized", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Export_AsEmployeeOrEngineer_Returns403Forbidden()
    {
        using var factory = new PrototypeApiFactory();

        foreach (var user in new[] { "employee", "engineer" })
        {
            using var client = await TestAuth.CreateAuthenticatedClientAsync(factory, user);
            var response = await client.GetAsync("/api/exports/tickets.csv");

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("application/problem+json", response.Content.Headers.ContentType?.ToString());
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("forbidden", body);
            Assert.Contains("只有 Admin 可以导出工单", body);
        }
    }

    [Fact]
    public async Task Export_AsAdmin_ReturnsCsvHeaderAndEightSeedRowsSortedByTicketId()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await TestAuth.CreateAuthenticatedClientAsync(factory, "admin");

        var response = await admin.GetAsync("/api/exports/tickets.csv");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.Equal("attachment", disposition?.DispositionType);
        Assert.NotNull(disposition?.FileName);
        var fileName = disposition!.FileName!.Trim('"');
        Assert.StartsWith("opsdesk-tickets-", fileName);
        Assert.EndsWith(".csv", fileName);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var rows = ParseCsv(Encoding.UTF8.GetString(bytes));
        Assert.Equal(ExpectedHeader, string.Join(",", rows[0]));
        Assert.Equal(9, rows.Count);
        Assert.All(rows.Skip(1), r => Assert.Equal(10, r.Length));
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7", "8"], rows.Skip(1).Select(r => r[0]).ToArray());

        var ticket1 = rows[1];
        Assert.Equal("空压机异响", ticket1[1]);
        Assert.Equal("EQ-001", ticket1[2]);
        Assert.Equal("Open", ticket1[3]);
        Assert.Equal("High", ticket1[4]);
        Assert.Equal("2026-12-12T22:55:15Z", ticket1[5]);
        Assert.Equal(string.Empty, ticket1[6]);
        Assert.Equal(string.Empty, ticket1[7]);
        Assert.Equal("Production", ticket1[8]);
        Assert.Equal("true", ticket1[9]);

        var ticket3 = rows[3];
        Assert.Equal("Closed", ticket3[3]);
        Assert.Equal("2026-12-13T09:20:00Z", ticket3[6]);
        Assert.Equal("admin", ticket3[7]);
        Assert.Equal("false", ticket3[9]);
    }

    [Fact]
    public async Task Export_WithStatusPriorityAndDepartmentFilters_ReturnsFilteredRows()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await TestAuth.CreateAuthenticatedClientAsync(factory, "admin");

        var highOpen = await GetRowsAsync(admin, "/api/exports/tickets.csv?status=Open&priority=High");
        Assert.Equal(["1", "5", "7"], highOpen.Skip(1).Select(r => r[0]).ToArray());

        var facility = await GetRowsAsync(admin, "/api/exports/tickets.csv?department=Facility");
        Assert.Equal(["2", "4", "6", "8"], facility.Skip(1).Select(r => r[0]).ToArray());

        var facilityClosed = await GetRowsAsync(admin, "/api/exports/tickets.csv?status=Closed&department=Facility");
        Assert.Equal(["4", "8"], facilityClosed.Skip(1).Select(r => r[0]).ToArray());

        var none = await GetRowsAsync(admin, "/api/exports/tickets.csv?department=NoSuchDept");
        Assert.Single(none);
    }

    [Fact]
    public async Task Export_HighPriorityOpenMatchesPadExpectedIds_157()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await TestAuth.CreateAuthenticatedClientAsync(factory, "admin");

        var rows = await GetRowsAsync(admin, "/api/exports/tickets.csv?priority=High");
        var highIds = rows.Skip(1).Select(r => int.Parse(r[0])).OrderBy(n => n).ToArray();
        Assert.Equal([1, 3, 5, 7], highIds);

        var openHighIds = rows.Skip(1)
            .Where(r => r[3] != "Closed")
            .Select(r => int.Parse(r[0]))
            .OrderBy(n => n)
            .ToArray();
        Assert.Equal([1, 5, 7], openHighIds);
    }

    [Fact]
    public async Task Export_EscapesCommasAndQuotes_AndKeepsTenColumns()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await TestAuth.CreateAuthenticatedClientAsync(factory, "admin");

        var create = await admin.PostAsJsonAsync(
            "/api/tickets",
            new CreateTicketRequest("含,逗号\"引号", "EQ-999", TicketPriority.Low),
            TestAuth.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var response = await admin.GetAsync("/api/exports/tickets.csv?status=Open&priority=Low");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains("\"含,逗号\"\"引号\"", raw);

        var rows = ParseCsv(raw);
        Assert.Equal(2, rows.Count);
        Assert.Equal("含,逗号\"引号", rows[1][1]);
        Assert.Equal("9", rows[1][0]);
        Assert.Equal("false", rows[1][9]);
    }

    [Fact]
    public async Task OpenApiJson_IsAnonymous_AndDeclaresBearerSecurityScheme()
    {
        using var factory = new PrototypeApiFactory();
        using var client = TestAuth.CreateAnonymousClient(factory);

        var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("application/json", response.Content.Headers.ContentType?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("OpsDesk API", json);
        Assert.Contains("securitySchemes", json);
        Assert.Contains("\"bearer\"", json);
        Assert.Contains("JWT", json);
        Assert.Contains("/api/auth/login", json);
        Assert.Contains("/api/exports/tickets.csv", json);
    }

    [Fact]
    public async Task ScalarUi_IsAnonymous_AndServesHtml()
    {
        using var factory = new PrototypeApiFactory();
        using var client = TestAuth.CreateAnonymousClient(factory);

        var response = await client.GetAsync("/scalar/v1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("text/html", response.Content.Headers.ContentType?.ToString());
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("scalar", html, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<List<string[]>> GetRowsAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        return ParseCsv(text);
    }

    /// <summary>最小 CSV 解析（支持引号、双引号转义与 CRLF），用于验证导出契约。</summary>
    private static List<string[]> ParseCsv(string text)
    {
        text = text.TrimStart('\uFEFF');
        var rows = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\r')
            {
                // 忽略，按 \n 断行
            }
            else if (c == '\n')
            {
                fields.Add(field.ToString());
                field.Clear();
                rows.Add(fields.ToArray());
                fields.Clear();
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            rows.Add(fields.ToArray());
        }

        return rows;
    }
}
