using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CadJobPortal.Security;
using CadJobPortal.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CadJobPortal.Tests;

public class ApiTests : IClassFixture<PortalFactory>
{
    private readonly PortalFactory _factory;

    public ApiTests(PortalFactory factory) => _factory = factory;

    private static MultipartFormDataContent Upload(string fileName, string content = "PartNumber,Length\nP-1,10\n")
    {
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(content)), "file", fileName);
        return form;
    }

    private async Task<string> SubmitAsync(HttpClient client, string fileName)
    {
        var response = await client.PostAsync("/api/automation/run-automation", Upload(fileName));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("job_id").GetString()!;
    }

    private async Task<HttpClient> ApproverClientAsync()
    {
        var (_, link) = await _factory.Services.GetRequiredService<ApproverService>()
            .AssignAsync("Test Approver", "test@example.com", isBackup: false);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(ApproverOnlyAttribute.HeaderName, link[(link.IndexOf("#t=", StringComparison.Ordinal) + 3)..]);
        return client;
    }

    [Fact]
    public async Task Portal_page_is_served()
    {
        var response = await _factory.CreateClient().GetAsync("/");

        response.EnsureSuccessStatusCode();
        Assert.Contains("CAD JOB PORTAL", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Upload_of_a_supported_file_is_queued()
    {
        string jobId = await SubmitAsync(_factory.CreateClient(), "plates.csv");

        Assert.Equal(8, jobId.Length);
    }

    [Fact]
    public async Task Upload_of_an_unsupported_file_is_rejected()
    {
        var response = await _factory.CreateClient().PostAsync("/api/automation/run-automation", Upload("virus.exe"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Admin_endpoints_refuse_requests_without_the_admin_key()
    {
        var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/automation/manager/jobs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/approvers")).StatusCode);
    }

    [Fact]
    public async Task Approver_endpoints_refuse_requests_without_a_valid_link()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(ApproverOnlyAttribute.HeaderName, "made-up-token");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/approver/jobs")).StatusCode);
    }

    [Fact]
    public async Task Approver_sees_a_pending_job_and_can_approve_it_once()
    {
        string jobId = await SubmitAsync(_factory.CreateClient(), "brackets.csv");
        var approver = await ApproverClientAsync();

        var jobs = await approver.GetStringAsync("/api/approver/jobs");
        Assert.Contains(jobId, jobs);

        var first = await approver.PostAsJsonAsync($"/api/approver/jobs/{jobId}/approve", new { note = "Looks good" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await approver.PostAsJsonAsync($"/api/approver/jobs/{jobId}/approve", new { note = "Again" });
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Approver_can_download_the_submitted_file()
    {
        string jobId = await SubmitAsync(_factory.CreateClient(), "download.csv");
        var approver = await ApproverClientAsync();

        string body = await approver.GetStringAsync($"/api/approver/jobs/{jobId}/file");

        Assert.StartsWith("PartNumber,Length", body);
    }
}
