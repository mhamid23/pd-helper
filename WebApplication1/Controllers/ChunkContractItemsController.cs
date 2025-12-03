using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Azure.AI.DocumentIntelligence;
using Azure.Identity;
using Azure;
using System.Text.RegularExpressions;
using WebApplication1.Models;
using OpenAI.Chat;
using Azure.AI.OpenAI;
using System.Text.Json;
using System.Dynamic;
using Microsoft.Azure.Cosmos;

namespace WebApplication1.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public partial class ChunkContractItemsController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly DefaultAzureCredential _defaultAzureCredential;
        private DocumentIntelligenceClient _documentIntelligenceClient;
        private CosmosClient _cosmosClient;


        private static readonly string[] s_invoiceKeywords =
           [
               "item", "description", "price", "amount", "quantity", "unit", "total", "system", "sku", "part"
           ];

        /// <summary>
        /// Matches currency formats in blob content, e.g. $1,234.56, 1,234.56, or 1234.56
        /// </summary>
        /// <returns></returns>
        [GeneratedRegex(@"\$?\d{1,3}(,\d{3})*(\.\d{2})?", RegexOptions.Compiled)]
        private static partial Regex s_currencyRegexCompiled();
        private static readonly Regex s_currencyRegex = s_currencyRegexCompiled();

        /// <summary>
        /// Matches date formats in blob names, e.g. 01.01.2023, 01/01/2023, or 010123
        /// </summary>
        /// <returns></returns>
        [GeneratedRegex(@"(\d{1,2}[.]\d{1,2}[.]\d{2,4})|(\d{1,2}[/]\d{1,2}[/]\d{2,4})|(\d{6})", RegexOptions.Compiled)]
        private static partial Regex s_dateRegexCompiled();
        private static readonly Regex s_dateRegex = s_dateRegexCompiled();

        /// <summary>
        /// Matches page number comments in markdown, e.g. <!-- PageNumber = "2" -->
        /// </summary>
        /// <returns></returns>
        [GeneratedRegex(@"<!--\s*PageNumber\s*=\s*""?\d+""?\s*-->", RegexOptions.Compiled)]
        private static partial Regex s_pageNumberRegexCompiled();
        private static readonly Regex s_pageNumberRegex = s_pageNumberRegexCompiled();

        /// <summary>
        /// Matches markdown headers, e.g. # Header, ## Subheader, ### Sub-subheader
        /// </summary>
        /// <returns></returns>
        [GeneratedRegex(@"^#+\s+.*$", RegexOptions.Compiled)]
        private static partial Regex s_markdownHeaderRegexCompiled();
        private static readonly Regex s_markdownHeaderRegex = s_markdownHeaderRegexCompiled();


        public ChunkContractItemsController(IConfiguration configuration)
        {
            _configuration = configuration;
            _defaultAzureCredential = new DefaultAzureCredential();

        }
        [HttpPost]
        public async Task<IActionResult> TestDocumentIntelligence(IFormCollection data, [FromHeader] string vendorId)
        {
            var file = data.Files.FirstOrDefault();
            if (file == null)
            {
                return BadRequest(new { status = "error", message = "No file provided" });
            }

            BinaryData base64File = null;
            if (file.Length == 0)
            {
                return BadRequest(new { status = "error", message = "File is empty" });
            }


            Console.WriteLine($"Processing blob: {file.FileName}");


            var analysis = await GetBlobAnalysisAsync(file);

            // todo: check if tables are double-represented in both tables and chunks
            var markDownChunks = ChunkMarkdownByHeadings(analysis);

            Console.WriteLine($"Chunked markdown into {markDownChunks.Count} sections.");

            ChunkedDocument chunkedDocument = new()
            {
                Metadata = new DocumentMetadata
                {
                    BlobName = file.FileName,
                    // can't effectively establish this at the moment, so we will spoof
                    VendorId = vendorId,
                    // todo: parse signature grid for effective date... not sure how consistent that will be...
                    EffectiveDate = ExtractDateTime(file.FileName)?.ToString("yyyy-MM-dd") ?? string.Empty
                },
                Chunks = [.. markDownChunks.Select(markDownChunks => new Chunk
             {
                 Id = Guid.NewGuid().ToString(),
                 Content = markDownChunks.Content,
                 SourcePage = markDownChunks.PageNumber,
                 SourceFile = file.FileName,
                 Embedding = [] // Placeholder for embeddings, to be filled later
             })],
            };

            if (analysis.Figures.Any())
            {
                // Figures do not appear to have relevance to this use case, so we will simply log a warning
                System.Console.WriteLine("Document contains figures which are not currently handled.");
            }

            chunkedDocument.TabularData = [];

            foreach (var table in analysis.Tables)
            {
                int pageNumber = table.BoundingRegions[0].PageNumber;

                var rowGroups = table.Cells.GroupBy(cell => cell.RowIndex).OrderBy(g => g.Key);
                var headerRow = rowGroups.FirstOrDefault();

                if (headerRow == null)
                    continue;

                var headers = headerRow.OrderBy(cell => cell.ColumnIndex)
                .Select(cell => cell.Content)
                .ToList();

                headers = await NormalizeHeadersAsync(headers);

                var dataRows = rowGroups.Skip(1)
                .Select(g => g.OrderBy(cell => cell.ColumnIndex)
                .Select(cell => cell.Content)
                .ToList())
                .ToList();

                var rows = CoalesceRows(chunkedDocument.Metadata, headers, dataRows, pageNumber);

                chunkedDocument.TabularData.AddRange(rows);
            }

            // add tabular data to cosmos db
            if (_cosmosClient == null)
            {
                var cosmosUrl = _configuration["CosmosDB:AccountEndpoint"];
                var cosmosKey = _configuration["CosmosDB:Key"];

                // _cosmosClient = new CosmosClient(cosmosUrl, _defaultAzureCredential, new CosmosClientOptions
                // {
                //     ConnectionMode = ConnectionMode.Gateway,
                // });
                _cosmosClient = new CosmosClient(cosmosUrl, new AzureKeyCredential(cosmosKey), new CosmosClientOptions
                {
                    ConnectionMode = ConnectionMode.Gateway,
                });
            }

            var container = _cosmosClient.GetDatabase("SampleDB").GetContainer("contractitemshistory");

            foreach (var item in chunkedDocument.TabularData)
            {
                System.Console.WriteLine(item);

                // get object from string
                await container.CreateItemAsync(item, new PartitionKey(vendorId));
            }

            return Ok(chunkedDocument);

        }




        private static List<(string Content, int PageNumber)> ChunkMarkdownByHeadings(AnalyzeResult analysis)
        {
            // find table sections
            List<(int offset, int length)> tableSections = [..analysis.Tables
         .Select(table => (table.Spans[0].Offset, table.Spans[0].Length))
         .OrderByDescending(tuple => tuple.Offset)];

            string markdown = analysis.Content;

            // remove table sections from markdown to avoid duplicating them in chunks
            // do it in reverse order to prevent changing index while removing sections
            foreach (var section in tableSections)
            {
                markdown = markdown.Remove(section.offset, section.length);
            }

            var lines = markdown.Split('\n');
            var chunks = new List<(string Content, int PageNumber)>();
            var currentChunk = new List<string>();
            int currentPage = 1;

            // Track header-only chunks to filter out repeated headers
            // todo: there is more optimization you could do here to compare header only chunks 
            // irrespective of header level e.g. ## This Header vs ### This Header
            // currently those would be considered different headers
            var headerLineCounts = new Dictionary<string, int>();

            // first pass: count header-only lines so we can filter out repeated headers later
            foreach (var line in lines)
            {
                var trimmed = line.Trim();

                // Only consider lines that are headers and do not contain newlines
                if (trimmed.Contains('\n') || !s_markdownHeaderRegex.IsMatch(trimmed))
                    continue;

                if (headerLineCounts.ContainsKey(trimmed))
                    headerLineCounts[trimmed]++;
                else
                    headerLineCounts[trimmed] = 1;
            }

            foreach (var line in lines)
            {
                if (line.StartsWith('#') && currentChunk.Count > 0)
                {
                    var chunkText = string.Join("\n", currentChunk).Trim();

                    // filter out repeated header chunks that are repeated more than 2 times
                    if (!IsRepeatedHeader(chunkText, headerLineCounts))
                        chunks.Add((chunkText, currentPage));

                    currentChunk.Clear();
                }

                if (line.StartsWith("[//]: # (page:"))
                {
                    var pageMarker = line.Trim();
                    var pageNumStr = pageMarker
                        .Replace("[//]: # (page:", string.Empty).Replace(")", string.Empty);

                    if (int.TryParse(pageNumStr, out int pageNum))
                        currentPage = pageNum;
                }

                // clean out page numbers 
                string noPageNumLine = s_pageNumberRegex.Replace(line, string.Empty);
                // clean out page breaks
                string cleanLine = noPageNumLine.Replace("<!-- PageBreak -->", string.Empty).Trim();

                if (!string.IsNullOrWhiteSpace(cleanLine))
                    currentChunk.Add(line);
            }

            if (currentChunk.Count > 0)
            {
                // Final chunk check: if the last chunk is a header-only repeated > 2 times, skip it
                var chunkText = string.Join("\n", currentChunk).Trim();

                if (!IsRepeatedHeader(chunkText, headerLineCounts))
                    chunks.Add((chunkText, currentPage));
            }

            return chunks;
        }

        private static bool IsRepeatedHeader(string chunkText, Dictionary<string, int> headerLineCounts)
        {
            bool isSingleLineChunk = chunkText.IndexOf('\n') == -1;
            bool isHeaderOnlyChunk = s_markdownHeaderRegex.IsMatch(chunkText);
            bool headerCountExists = headerLineCounts.TryGetValue(chunkText, out int count);
            bool isFrequentlyRepeated = count > 2;

            return isSingleLineChunk
                && isHeaderOnlyChunk
                && headerCountExists
                && isFrequentlyRepeated;
        }

        private async Task<AnalyzeResult> GetBlobAnalysisAsync(IFormFile file)
        {

            BinaryData base64File = null;
            if (file.Length == 0)
            {
                return null;
            }

            using (var memoryStream = new MemoryStream())
            {
                await file.CopyToAsync(memoryStream);
                base64File = BinaryData.FromBytes(memoryStream.ToArray());
            }



            AnalyzeDocumentOptions analyzeRequestOptions = new AnalyzeDocumentOptions("prebuilt-layout", base64File);

            var endpoint = _configuration["AzureDocumentIntelligence:Endpoint"];

            if (_documentIntelligenceClient == null)
            {
                _documentIntelligenceClient = new DocumentIntelligenceClient(
new Uri(endpoint),
_defaultAzureCredential,

new DocumentIntelligenceClientOptions
{
    Diagnostics =
{
        IsLoggingContentEnabled = true
}
});
            }

            var operation = _documentIntelligenceClient.AnalyzeDocument(WaitUntil.Started, analyzeRequestOptions);

            var results = await operation.WaitForCompletionAsync();



            return results.Value;
        }

        private static bool IsInvoiceTable(List<string> headers, List<List<string>> rows)
        {
            if (headers == null || rows == null || rows.Count < 2)
                return false;

            var lowerHeaders = headers.Select(h => h?.ToLowerInvariant() ?? "").ToList();

            bool hasInvoiceKeywords = s_invoiceKeywords.Count(k => lowerHeaders.Any(h => h.Contains(k))) >= 2;
            bool hasCurrency = rows.SelectMany(r => r)
                                   .Any(cell => s_currencyRegex.IsMatch(cell ?? ""));
            bool isConsistent = rows.Select(r => r.Count).Distinct().Count() == 1;

            return hasInvoiceKeywords && hasCurrency && isConsistent;
        }

        private async Task<List<string>> NormalizeHeadersAsync(List<string> headers)
        {
            var joinedHeaders = string.Join(", ", headers.Select(r => $"[{string.Join(", ", r)}]"));

            var openAiKey = _configuration["AzureOpenAI:ApiKey"];
            var openAiEndpoint = _configuration["AzureOpenAI:Endpoint"];
            var model = _configuration["AzureOpenAI:CHAT_DEPLOYMENT"];

            var openAIClient = new AzureOpenAIClient(
                        new Uri(openAiEndpoint),
                        _defaultAzureCredential);

            ChatClient chatClient = openAIClient.GetChatClient(model);

            var openAIResponse = await chatClient.CompleteChatAsync([
                new SystemChatMessage("""
 			Identify the header text that is representative of a item # in this contract or contract ammendment table. If none of the headers appear to be representative of an item #, then return an empty string. If you find the header text, return it as a single string without any additional text or formatting.
 			"""),
             new UserChatMessage($"Header: {joinedHeaders}"),
             ]);

            var itemNumberHeader = openAIResponse?.Value?.Content?[0]?.Text?.Trim() ?? string.Empty;

            var hIdx = headers.FindIndex(h => h.Equals(itemNumberHeader, StringComparison.OrdinalIgnoreCase));

            if (hIdx >= 0)
                headers[hIdx] = "itemNumber"; // Normalize the header to a standard name
            else
                Console.WriteLine($"Unable to identify item number header from the following headers. This may result in unusable data persisted to Cosmos DB. {joinedHeaders}");

            return headers;
        }

        private List<dynamic> CoalesceRows(DocumentMetadata metadata, List<string> headers, List<List<string>> rows, int pageNumber)
        {
            var result = new List<dynamic>();

            foreach (var row in rows)
            {
                dynamic rowObject = new ExpandoObject();

                var rowDict = (IDictionary<string, object?>)rowObject;
                rowDict["pageNumber"] = pageNumber;
                rowDict["id"] = Guid.NewGuid().ToString();
                rowDict["vendorId"] = metadata.VendorId;
                rowDict["sourceFile"] = metadata.BlobName;
                rowDict["effectiveDate"] = metadata.EffectiveDate;

                for (int i = 0; i < Math.Min(headers.Count, row.Count); i++)
                {
                    rowDict[headers[i]] = row[i];
                }

                // string jsonRow = JsonSerializer.Serialize(rowObject, new JsonSerializerOptions
                // {
                //     PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                //     WriteIndented = true
                // });

                result.Add(rowObject);
            }

            return result;
        }

        private DateTime? ExtractDateTime(string blobName)
        {
            // Extract effective date from blob name
            DateTime? effectiveDate = null;
            var dateMatch = s_dateRegex.Match(blobName);

            // no date found in blob name
            if (!dateMatch.Success)
                return null;

            string dateStr = dateMatch.Value;
            Console.WriteLine($"Found date string in blob name: {dateStr}");

            // Try to parse the date based on its format
            if (dateStr.Contains('.'))
            {
                // Handle dot-separated dates: DD.MM.YYYY or DD.MM.YY
                string[] parts = dateStr.Split('.');
                if (parts.Length == 3)
                {
                    // Ensure year has 4 digits if it's 2 digits
                    if (parts[2].Length == 2)
                        parts[2] = "20" + parts[2]; // Assuming 20xx for two-digit years

                    if (DateTime.TryParse($"{parts[0]}/{parts[1]}/{parts[2]}", out DateTime parsedDate))
                        effectiveDate = parsedDate;
                }
            }
            else if (dateStr.Contains('/'))
            {
                // Handle slash-separated dates: DD/MM/YYYY or DD/MM/YY
                string[] parts = dateStr.Split('/');
                if (parts.Length == 3)
                {
                    // Ensure year has 4 digits if it's 2 digits
                    if (parts[2].Length == 2)
                        parts[2] = "20" + parts[2]; // Assuming 20xx for two-digit years

                    if (DateTime.TryParse($"{parts[0]}/{parts[1]}/{parts[2]}", out DateTime parsedDate))
                        effectiveDate = parsedDate;
                }
            }
            else if (dateStr.Length == 6)
            {
                // Handle format without separators: DDMMYY
                string day = dateStr[..2];
                string month = dateStr.Substring(2, 2);
                string year = string.Concat("20", dateStr.AsSpan(4, 2)); // Assuming 20xx for two-digit years

                if (DateTime.TryParse($"{day}/{month}/{year}", out DateTime parsedDate))
                    effectiveDate = parsedDate;
            }

            if (effectiveDate.HasValue)
                Console.WriteLine($"Extracted effective date: {effectiveDate}");
            else
                Console.WriteLine($"Found date string {dateStr} but could not parse it as a valid date");

            return effectiveDate;
        }

    }
}