using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DataversePrototype.Contracts;
using DataversePrototype.Data;
using Xunit;

namespace DataversePrototype.Tests;

/// <summary>
/// PAD Excel 流输出 CSV ↔ 本地 API High + 未闭环 对账，随 dotnet test（及 CI）自动执行。
/// 对应本地演示脚本 scripts/verify-pad-high-open.ps1，期望 #1/#5/#7。
/// </summary>
public sealed class PadCsvConsistencyTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task PadExcelCsv_MatchesApiHighOpenTickets_Expected157()
    {
        var csvPath = FindRepoFile("high-priority-open-2026-12-13.csv");
        var csvIds = ReadTicketIds(csvPath);
        Assert.Equal([1, 5, 7], csvIds);

        using var factory = new PrototypeApiFactory();
        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Add("X-Demo-User", "admin");

        var tickets = (await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets?priority=High", JsonOptions))!;
        var apiIds = tickets
            .Where(t => t.Status != TicketStatus.Closed)
            .Select(t => t.TicketNumber)
            .OrderBy(n => n)
            .ToArray();

        Assert.Equal(csvIds, apiIds);
        Assert.Equal([1, 5, 7], apiIds);
    }

    private static string FindRepoFile(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"{fileName} not found from test output directory");
    }

    private static int[] ReadTicketIds(string csvPath)
    {
        var lines = File.ReadAllLines(csvPath)
            .Skip(1)
            .Where(line => !string.IsNullOrWhiteSpace(line));
        return lines
            .Select(line => int.Parse(line.Split(',')[0].Trim().TrimStart('\uFEFF')))
            .OrderBy(n => n)
            .ToArray();
    }
}
