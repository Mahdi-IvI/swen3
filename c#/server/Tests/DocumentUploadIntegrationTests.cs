using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using NUnit.Framework;

namespace Tests;

[TestFixture]
[Category("Integration")]
public sealed class DocumentUploadIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Test]
    public async Task AdminCanCreateFolderAndUploadProbePdfIntoIt()
    {
        var baseUrl = Environment.GetEnvironmentVariable("INTEGRATION_TEST_BASE_URL")
                      ?? "http://localhost:5176";
        var username = Environment.GetEnvironmentVariable("INTEGRATION_TEST_USERNAME") ?? "admin";
        var password = Environment.GetEnvironmentVariable("INTEGRATION_TEST_PASSWORD") ?? "admin123";
        using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        Assert.That(loginResponse.IsSuccessStatusCode, Is.True,
            $"Login failed with {(int)loginResponse.StatusCode}: {await loginResponse.Content.ReadAsStringAsync()}");
        var login = await loginResponse.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions);
        Assert.That(login?.Token, Is.Not.Null.And.Not.Empty, "Login response did not contain a token.");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);

        int? folderId = null;
        int? documentId = null;
        try
        {
            var folderResponse = await client.PostAsJsonAsync("/api/folders", new
            {
                name = "test ordner",
                description = "Integrationstest"
            });
            Assert.That(folderResponse.IsSuccessStatusCode, Is.True,
                $"Folder creation failed with {(int)folderResponse.StatusCode}: {await folderResponse.Content.ReadAsStringAsync()}");
            var folder = await folderResponse.Content.ReadFromJsonAsync<FolderResponse>(JsonOptions);
            folderId = folder?.Id;
            Assert.That(folder?.Id, Is.GreaterThan(0));
            Assert.That(folder!.Name, Is.EqualTo("test ordner"));

            var pdfPath = Path.Combine(AppContext.BaseDirectory, "TestData", "probe.pdf");
            Assert.That(File.Exists(pdfPath), Is.True, $"Integration test PDF not found: {pdfPath}");
            using var multipart = new MultipartFormDataContent();
            multipart.Add(new StringContent("probe"), "Name");
            multipart.Add(new StringContent("Integrationstest-Datei"), "Description");
            multipart.Add(new StringContent(folder.Id.ToString()), "ContainingFolder");
            await using var pdfStream = File.OpenRead(pdfPath);
            using var pdfContent = new StreamContent(pdfStream);
            pdfContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            multipart.Add(pdfContent, "File", "probe.pdf");

            var uploadResponse = await client.PostAsync("/api/documents/upload", multipart);
            Assert.That(uploadResponse.IsSuccessStatusCode, Is.True,
                $"Upload failed with {(int)uploadResponse.StatusCode}: {await uploadResponse.Content.ReadAsStringAsync()}");
            var document = await uploadResponse.Content.ReadFromJsonAsync<DocumentResponse>(JsonOptions);
            documentId = document?.Id;
            Assert.That(document?.Id, Is.GreaterThan(0));
            Assert.That(document!.FileName, Is.EqualTo("probe.pdf"));
            Assert.That(document.ContainingFolder, Is.EqualTo(folder.Id));

            var getResponse = await client.GetAsync($"/api/documents/{document.Id}");
            Assert.That(getResponse.IsSuccessStatusCode, Is.True,
                $"Could not retrieve uploaded document: {(int)getResponse.StatusCode}");
            var storedDocument = await getResponse.Content.ReadFromJsonAsync<DocumentResponse>(JsonOptions);
            Assert.That(storedDocument?.ContainingFolder, Is.EqualTo(folder.Id));
            Assert.That(storedDocument?.FileName, Is.EqualTo("probe.pdf"));
        }
        finally
        {
            if (documentId is > 0)
            {
                using var deleteDocument = await client.DeleteAsync($"/api/documents/{documentId}");
                Assert.That(deleteDocument.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), "Document cleanup failed.");
            }

            if (folderId is > 0)
            {
                using var deleteFolder = await client.DeleteAsync($"/api/folders/{folderId}");
                Assert.That(deleteFolder.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), "Folder cleanup failed.");
            }
        }
    }

    private sealed record TokenResponse(string Token);
    private sealed record FolderResponse(int Id, string Name);
    private sealed record DocumentResponse(int Id, string FileName, int? ContainingFolder);
}
