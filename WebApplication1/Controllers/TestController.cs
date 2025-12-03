using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Cosmos;
using Newtonsoft.Json;
using OpenAI.Chat;
using Azure.AI.DocumentIntelligence;
using WebApplication1.Models;
using System.Text.RegularExpressions;
using System.Text;
using System.Net;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;
using Azure.Search.Documents.Indexes.Models;
using Azure.Search.Documents.Indexes;
using ClosedXML.Excel;
using System.Data;

namespace WebApplication1.Controllers
{
    [ApiController]
    [Route("api/[controller]/[action]")]
    public partial class TestController : ControllerBase
    {

        private readonly IConfiguration _configuration;
        private readonly Boolean useAzureKeys;
        private readonly DefaultAzureCredential _defaultAzureCredential;
        public TestController(IConfiguration configuration)
        {
            _configuration = configuration;
            useAzureKeys = _configuration.GetValue<bool>("UseAzureKeys");
            _defaultAzureCredential = new DefaultAzureCredential();
        }

        [GeneratedRegex("[^0-9a-zA-Z_-]")]
        private static partial Regex MatchInSetRegex();

        [HttpGet]
        public async Task<IActionResult> FixContractItems()
        {
            var cosmosUrl = _configuration["CosmosDB:AccountEndpoint"];
            var cosmosKey = _configuration["CosmosDB:Key"];

            CosmosClient cosmosClient;
           
                cosmosClient = new CosmosClient(cosmosUrl, new AzureKeyCredential(cosmosKey), new CosmosClientOptions
                {
                    ConnectionMode = ConnectionMode.Gateway,
                });
          

            var container = cosmosClient.GetDatabase("SampleDB").GetContainer("contractitemshistory");

            var query = "SELECT * FROM c";
            var iterator = container.GetItemQueryIterator<dynamic>(query);

            while (iterator.HasMoreResults)
            {
                var response = await iterator.ReadNextAsync();
                foreach (var item in response)
                {
                    // Fix the item here
                    // For example, you can update a property or remove an invalid character
                    item["Item Number"] = item.itemNumber;

                    // Save the updated item back to Cosmos DB
                    await container.ReplaceItemAsync(item, item.id.ToString());
                }
            }

            return Ok(new { status = "success", message = "Contract items fixed successfully" });
        }


        [HttpPost]
        public async Task<IActionResult> TestCosmos([FromBody] string input)
        {
            var cosmosUrl = _configuration["CosmosDB:AccountEndpoint"];
            var cosmosKey = _configuration["CosmosDB:Key"];

            CosmosClient cosmosClient;
            // if (useAzureKeys)
            // {
                cosmosClient = new CosmosClient(cosmosUrl, new AzureKeyCredential(cosmosKey)
                 , new CosmosClientOptions
                 {
                     ConnectionMode = ConnectionMode.Gateway,
                 });
            // }
            // else
            // {
            //     cosmosClient = new CosmosClient(cosmosUrl, _defaultAzureCredential, new CosmosClientOptions
            //     {
            //         ConnectionMode = ConnectionMode.Gateway,
            //     });
            // }


            var container = cosmosClient.GetDatabase("SampleDB").GetContainer("persons");

            var person = new
            {
                id = Guid.NewGuid().ToString(),
                name = input,
                age = 30,
                city = "New York",
                addresses = new List<object>
        {
          new { street = "123 Main St", city = "New York", state = "NY" },
          new { street = "456 Elm St", city = "Los Angeles", state = "CAA" }
        },
            };

            // get all json files from path "C:/mehlam/"
            // var directoryPath = "C:/mehlam/";
            // var jsonFiles = System.IO.Directory.GetFiles(directoryPath, "*.json");

            // foreach (var file in jsonFiles)
            // {


            //     var jsonContent = System.IO.File.ReadAllText(file);
            //     System.Console.WriteLine($"Json content: {jsonContent}");

            //     // insert all data from json file into cosmos db
            //     var jsonData = JsonConvert.DeserializeObject<List<Dictionary<string, object>>>(jsonContent);
            //     foreach (var item in jsonData)
            //     {

            //         try
            //         {
            //             var itemId = item["id"].ToString();
            //             var response = container.CreateItemAsync(item, new PartitionKey(itemId)).Result;
            //         }
            //         catch (CosmosException ex)
            //         {
            //             System.Console.WriteLine($"Error creating item: {ex.Message}");
            //         }
            //     }
            // }


            try
            {
                var response = container.CreateItemAsync(person, new PartitionKey(person.id)).Result;
                return Ok(new { status = "success", message = "Item created successfully", item = person });
            }
            catch (CosmosException ex)
            {
                return StatusCode((int)ex.StatusCode, new { status = "error", message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { status = "error", message = ex.Message });
            }

        }

        [HttpGet]
        public IActionResult TestCosmosGet()
        {
            var cosmosUrl = _configuration["CosmosDB:AccountEndpoint"];
            var cosmosKey = _configuration["CosmosDB:AccountKey"];

            CosmosClient cosmosClient;
            if (useAzureKeys)
            {
                cosmosClient = new CosmosClient(cosmosUrl, new AzureKeyCredential(cosmosKey)
                 , new CosmosClientOptions
                 {
                     ConnectionMode = ConnectionMode.Gateway,
                 });
            }
            else
            {
                cosmosClient = new CosmosClient(cosmosUrl, _defaultAzureCredential, new CosmosClientOptions
                {
                    ConnectionMode = ConnectionMode.Gateway,
                });
            }

            var container = cosmosClient.GetDatabase("SampleDb").GetContainer("persons");

            var query = "SELECT * FROM c";
            var iterator = container.GetItemQueryIterator<dynamic>(query);

            var results = new List<dynamic>();
            while (iterator.HasMoreResults)
            {
                var response = iterator.ReadNextAsync().Result;
                results.AddRange(response);
            }

            return Ok(new { status = "success", message = "Items retrieved successfully", items = results });
        }

        [HttpPost]
        public async Task<IActionResult> TestOpenAi([FromBody] string message)
        {
            var openAiKey = _configuration["AzureOpenAI:ApiKey"];
            var openAiEndpoint = _configuration["AzureOpenAI:Endpoint"];
            var model = _configuration["AzureOpenAI:CHAT_DEPLOYMENT"];

            try
            {

                AzureOpenAIClient openAIClient;
                if (useAzureKeys)
                {
                    openAIClient = new AzureOpenAIClient(
                      new Uri(openAiEndpoint),
                      new AzureKeyCredential(openAiKey));
                }
                else
                {
                    openAIClient = new AzureOpenAIClient(
                      new Uri(openAiEndpoint),
                      _defaultAzureCredential);
                }


                ChatClient chatClient = openAIClient.GetChatClient(model);



                var requestOptions = new ChatCompletionOptions()
                {
                    MaxOutputTokenCount = 4096,
                    Temperature = 1.0f,
                    TopP = 1.0f,

                };

                List<ChatMessage> messages = new List<ChatMessage>()
{
    new SystemChatMessage("You are a helpful assistant."),
    new UserChatMessage("What is the capital of france?"),
};

                var response = chatClient.CompleteChat(messages, requestOptions);


                var finalResponse = response.Value;


                return Ok(new
                {
                    status = "success",
                    message = "OpenAI response received successfully",
                    // response = response.Value.Content
                    response = finalResponse
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());
                return StatusCode(500, new { status = "error", message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> TestBlobStorage(IFormCollection data)
        {
            var file = data.Files.FirstOrDefault();
            var blobEndpoint = _configuration["AzureBlobStorage:Endpoint"];

            BlobServiceClient blobServiceClient;
            if (useAzureKeys)
            {
                blobServiceClient = new BlobServiceClient("blobEndpoint");
            }
            else
            {
                blobServiceClient = new BlobServiceClient(
                new Uri(blobEndpoint),
                _defaultAzureCredential);
            }



            var containerName = "testcontainer";
            var containerClient = blobServiceClient.GetBlobContainerClient(containerName);

            try
            {
                // Ensure the container exists
                await containerClient.CreateIfNotExistsAsync();

                var fileExt = System.IO.Path.GetExtension(file.FileName).ToLowerInvariant();
                var newFileName = $"{Guid.NewGuid()}{fileExt}";

                // Upload the file
                var blobClient = containerClient.GetBlobClient(newFileName);
                using (var stream = file.OpenReadStream())
                {
                    await blobClient.UploadAsync(stream, true);
                }

                return Ok(new { status = "success", message = "File uploaded successfully", fileName = newFileName });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { status = "error", message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> TestDocumentIntelligence(IFormCollection data)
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

            try
            {
                using (var memoryStream = new MemoryStream())
                {
                    await file.CopyToAsync(memoryStream);
                    base64File = BinaryData.FromBytes(memoryStream.ToArray());
                }

                var endpoint = _configuration["AzureDocumentIntelligence:Endpoint"];
                var apiKey = _configuration["AzureDocumentIntelligence:ApiKey"];

                // Log configuration for debugging
                Console.WriteLine($"Document Intelligence Endpoint: {endpoint}");
                Console.WriteLine($"Using Azure Keys: {useAzureKeys}");
                Console.WriteLine($"Client IP might need to be added to allowed IPs in Azure portal");

                // Create the analyze request with document format specification
                        AnalyzeDocumentOptions analyzeRequestOptions = new AnalyzeDocumentOptions("prebuilt-layout", base64File);


                // Create the client
                DocumentIntelligenceClient documentIntelligenceClient;
                if (useAzureKeys)
                {
                    documentIntelligenceClient = new DocumentIntelligenceClient(
                        new Uri(endpoint),
                        new AzureKeyCredential(apiKey),
                        new DocumentIntelligenceClientOptions
                        {
                            Diagnostics = { IsLoggingContentEnabled = true }
                        });
                }
                else
                {
                    documentIntelligenceClient = new DocumentIntelligenceClient(
                      new Uri(endpoint),
                      _defaultAzureCredential,
                      new DocumentIntelligenceClientOptions
                      {
                          Diagnostics = { IsLoggingContentEnabled = true }
                      });
                }

               

                // Try to use "prebuilt-document" instead of "prebuilt-layout"
                const string modelId = "prebuilt-document";
                Console.WriteLine($"Using model: {modelId}");

                // Start the analyze operation (use AnalyzeDocumentAsync to ensure proper async operation)
                Console.WriteLine("Starting document analysis...");
                var operation = await documentIntelligenceClient.AnalyzeDocumentAsync(
                  WaitUntil.Started,
                  analyzeRequestOptions);

                Console.WriteLine("Waiting for analysis completion...");
                var results = await operation.WaitForCompletionAsync();
                Console.WriteLine("Document analysis completed");

                return Ok(new
                {
                    status = "success",
                    message = "Document analysis completed successfully",
                    results = results
                });
            }
            catch (RequestFailedException ex)
            {
                Console.WriteLine($"Error: {ex.Status} - {ex.Message}");
                Console.WriteLine($"Error details: {ex}");

                var error = new
                {
                    status = "error",
                    message = ex.Message,
                    errorCode = ex.ErrorCode,
                    details = ex.ToString(),
                    possibleIssues = new[] {
        "Network access restrictions (IP filtering is enabled)",
        "Private endpoint connection requirements",
        "Invalid model name",
        "Authentication issues with the provided credentials"
      }
                };

                return StatusCode((int)ex.Status, error);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"General error: {ex}");
                return StatusCode(500, new
                {
                    status = "error",
                    message = ex.Message,
                    details = ex.ToString()
                });
            }
        }
        [HttpPost]
        public async Task<IActionResult> TestAiSearchCreateIndexAsync(string searchIndexName)
        {

            try
            {
                var searchServiceEndpoint = _configuration["AzureAISearch:Endpoint"];
                var searchServiceApiKey = _configuration["AzureAISearch:ApiKey"];


                SearchIndexClient searchIndexClient;
                if (useAzureKeys)
                {
                    searchIndexClient = new SearchIndexClient(
                    new Uri(searchServiceEndpoint),
                    new AzureKeyCredential(searchServiceApiKey));
                }
                else
                {
                    searchIndexClient = new SearchIndexClient(
                    new Uri(searchServiceEndpoint),
                    _defaultAzureCredential);
                }

                string vectorSearchConfigName = "my-vector-config";
                string vectorSearchProfile = "my-vector-profile";
                var index = new SearchIndex(searchIndexName)
                {
                    VectorSearch = new()
                    {
                        Algorithms =
                {
                    new HnswAlgorithmConfiguration(vectorSearchConfigName)
                },
                        Profiles =
                {
                    new VectorSearchProfile(vectorSearchProfile, vectorSearchConfigName)
                }
                    },
                    Fields =
            {
                new SimpleField("id", SearchFieldDataType.String) { IsKey = true },
                new SearchableField("content") { AnalyzerName = LexicalAnalyzerName.EnMicrosoft },
                new SimpleField("category", SearchFieldDataType.String) { IsFacetable = true },
                new SimpleField("sourcepage", SearchFieldDataType.String) { IsFacetable = true },
                new SimpleField("sourcefile", SearchFieldDataType.String) { IsFacetable = true },
                new SearchField("embedding", SearchFieldDataType.Collection(SearchFieldDataType.Single))
                {
                    VectorSearchDimensions = 1536,
                    IsSearchable = true,
                    VectorSearchProfileName = vectorSearchProfile,
                }
            },
                    SemanticSearch = new()
                    {
                        Configurations =
                {
                    new SemanticConfiguration("default", new()
                    {
                        ContentFields =
                        {
                            new SemanticField("content")
                        }
                    })
                }
                    }
                };

                System.Console.WriteLine($"Creating {searchIndexName} search index");

                await searchIndexClient.CreateOrUpdateIndexAsync(index);

                return Ok(new
                {
                    status = "success",
                    message = $"Search index '{searchIndexName}' created successfully"
                });
            }
            catch (System.Exception ex)
            {

                return StatusCode(500, new { status = "error", message = ex.Message });
            }

        }



        [HttpPost]
        public async Task<IActionResult> TestIndexDocumentAsync(IFormCollection data, [FromQuery] string searchIndexName)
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

            SearchIndexClient searchIndexClient;
            var azureSearchServiceEndpoint = _configuration["AzureAISearch:Endpoint"];
            var azureSearchApiKey = _configuration["AzureAISearch:ApiKey"];
            if (useAzureKeys)
            {
                searchIndexClient = new SearchIndexClient(
                    new Uri(azureSearchServiceEndpoint),
                    new AzureKeyCredential(azureSearchApiKey));
            }
            else
            {
                searchIndexClient = new SearchIndexClient(
                    new Uri(azureSearchServiceEndpoint),
                    _defaultAzureCredential);
            }

            var indexNames = searchIndexClient.GetIndexNamesAsync();

            await foreach (var page in indexNames.AsPages())
            {
                // Check if the index exists
                if (!page.Values.Any(name => name.Equals(searchIndexName, StringComparison.OrdinalIgnoreCase)))
                {
                    return BadRequest(new { status = "error", message = $"Search index '{searchIndexName}' does not exist" });
                }
            }

            try
            {
                using (var memoryStream = new MemoryStream())
                {
                    await file.CopyToAsync(memoryStream);
                    base64File = BinaryData.FromBytes(memoryStream.ToArray());
                }

                       AnalyzeDocumentOptions analyzeRequestOptions = new AnalyzeDocumentOptions("prebuilt-layout", base64File);


                var endpoint = _configuration["AzureDocumentIntelligence:Endpoint"];
                var apiKey = _configuration["AzureDocumentIntelligence:ApiKey"];

                var credential = new AzureCliCredential();
                DocumentIntelligenceClient documentIntelligenceClient;
                if (useAzureKeys)
                {
                    documentIntelligenceClient = new DocumentIntelligenceClient(
                        new Uri(endpoint),
                        new AzureKeyCredential(apiKey),
                        new DocumentIntelligenceClientOptions
                        {
                            Diagnostics =
                          {
                    IsLoggingContentEnabled = true
                          }
                        });
                }
                else
                {
                    documentIntelligenceClient = new DocumentIntelligenceClient(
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

                var operation = documentIntelligenceClient.AnalyzeDocument(WaitUntil.Started, analyzeRequestOptions);

                var results = await operation.WaitForCompletionAsync();



                var pageMap = CreatePageMap(results);
                var sections = CreateSections(pageMap, file.FileName);

                await IndexSectionsAsync(sections, searchIndexName);



                return Ok(new
                {
                    status = "success",
                    message = "Document Indexed successfully",
                });
            }
            catch (System.Exception ex)
            {

                return StatusCode(500, new { status = "error", message = ex.Message });
            }

        }


        [HttpPost]
        public async Task<IActionResult> TestPromptAiSearchAsync([FromBody] PromptRequestModel request)
        {
            var azureSearchServiceEndpoint = _configuration["AzureAISearch:Endpoint"];
            var azureSearchApiKey = _configuration["AzureAISearch:ApiKey"];


            SearchClient searchClient;
            if (useAzureKeys)
            {
                searchClient = new SearchClient(
                                        new Uri(azureSearchServiceEndpoint), request.searchIndex, new AzureKeyCredential(azureSearchApiKey));
            }
            else
            {
                searchClient = new SearchClient(
                                        new Uri(azureSearchServiceEndpoint), request.searchIndex, _defaultAzureCredential);
            }

            var openAiKey = _configuration["AzureOpenAI:ApiKey"];
            var openAiEndpoint = _configuration["AzureOpenAI:Endpoint"];
            var model = _configuration["AzureOpenAI:CHAT_DEPLOYMENT"];




            AzureOpenAIClient openAIClient;
            if (useAzureKeys)
            {
                openAIClient = new AzureOpenAIClient(
                  new Uri(openAiEndpoint),
                  new AzureKeyCredential(openAiKey));
            }
            else
            {
                openAIClient = new AzureOpenAIClient(
                  new Uri(openAiEndpoint),
                  _defaultAzureCredential);
            }

            // step 1
            // use llm to get query if retrieval mode is not vector
            ChatClient chatClient = openAIClient.GetChatClient(model);

            var requestOptions = new ChatCompletionOptions()
            {
                MaxOutputTokenCount = 4096,
                Temperature = 1.0f,
                TopP = 1.0f,

            };
            List<ChatMessage> messages = new List<ChatMessage>()
        {

          new SystemChatMessage(@"You are a helpful AI assistant, generate search query for followup question.
                                    Make your response simple and precise. Return the query only, do not return any other text.
                                    e.g.
                                    Northwind Health Plus AND standard plan.
                                    standard plan AND dental AND employee benefit.
                                    ")
        };

            messages.Add(new UserChatMessage(request.prompt));

            var response = await chatClient.CompleteChatAsync(messages, requestOptions);


            var query = response.Value.Content[0].Text;

            // step 2
            // use query to search related docs
            var documentContentList = await QueryDocumentsAsync(request.prompt, request.searchIndex);

            string documentContents = string.Empty;
            if (documentContentList.Length == 0)
            {
                documentContents = "no source available.";
            }
            else
            {
                documentContents = string.Join("\r", documentContentList.Select(x => $"{x.Title}:{x.Content}"));
            }

            // step 3
            // put together related docs and conversation history to generate answer

            var answerChat = new SystemChatMessage(
        "You are a system assistant who helps the company employees with their questions. Be brief in your answers");


            var prompt = $$$"""
            ## Source ##
            {{{documentContents}}}
            ## End ##
            Provide brief thoughts on how you came up with the answer, e.g. what sources you used, what you thought about, etc.
            If you can't answer a question with the information available in the source, please say you can't answer it. Do not use general knowledge.
            Add a source reference to the end of each sentence. e.g. Apple is a fruit [reference1.pdf][reference2.pdf].
            Your answer always will be in valid json whether you find relevant data or not.
            {
                "answer": "There is no information available on that subject.",
                "thoughts": "Did not find any relevant information."
            }
            ## Valid Answer Example: ##
            {
                "answer": "If the patient discloses after you have already started seeing them for other reasons and the note was already written. [reference1.pdf][reference2.pdf]",
                "thoughts": "I found a similar case in document x and used that to extrapolate an answer."
            }
            ## End Example ##
            """;
            messages.Add(new UserChatMessage(prompt));



            var promptExecutingSetting = new ChatCompletionOptions()
            {
                MaxOutputTokenCount = 1024,
                Temperature = 0.5f,
            };

            var answerResponse = await chatClient.CompleteChatAsync(messages, promptExecutingSetting);
            var answerJson = answerResponse.Value.Content[0].Text;
            var answerObject = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(answerJson);
            var ans = answerObject.GetProperty("answer").GetString() ?? throw new InvalidOperationException("Failed to get answer");
            var thoughts = answerObject.GetProperty("thoughts").GetString() ?? throw new InvalidOperationException("Failed to get thoughts");


            return Ok(new
            {
                status = "success",
                message = "Prompt AI search completed successfully",
                answer = ans,
                thoughts = thoughts,
                query = query,
                documents = documentContentList
            });

        }
        private List<PageDetail> CreatePageMap(Azure.Response<AnalyzeResult> results)
        {
            var offset = 0;
            List<PageDetail> pageMap = [];

            var pages = results.Value.Pages;
            for (var i = 0; i < pages.Count; i++)
            {
                IReadOnlyList<DocumentTable> tablesOnPage;
                if (results.Value.Tables.Any(t => t.BoundingRegions == null || !t.BoundingRegions.Any()))
                {
                    tablesOnPage = results.Value.Tables.ToList();
                }
                else
                {
                    tablesOnPage = results.Value.Tables
                        .Where(t => t.BoundingRegions[0].PageNumber == i + 1).ToList();
                }


                // Mark all positions of the table spans in the page
                int pageIndex = pages[i].Spans[0].Offset;
                int pageLength = pages[i].Spans[0].Length;
                int[] tableChars = Enumerable.Repeat(-1, pageLength).ToArray();
                for (var tableId = 0; tableId < tablesOnPage.Count; tableId++)
                {
                    foreach (DocumentSpan span in tablesOnPage[tableId].Spans)
                    {
                        // Replace all table spans with "tableId" in tableChars array
                        for (var j = 0; j < span.Length; j++)
                        {
                            int index = span.Offset - pageIndex + j;
                            if (index >= 0 && index < pageLength)
                            {
                                tableChars[index] = tableId;
                            }
                        }
                    }
                }

                // Build page text by replacing characters in table spans with table HTML
                StringBuilder pageText = new();
                HashSet<int> addedTables = [];
                for (int j = 0; j < tableChars.Length; j++)
                {
                    if (tableChars[j] == -1)
                    {
                        pageText.Append(results.Value.Content[pageIndex + j]);
                    }
                    else if (!addedTables.Contains(tableChars[j]))
                    {
                        pageText.Append(TableToHtml(tablesOnPage[tableChars[j]]));
                        addedTables.Add(tableChars[j]);
                    }
                }

                pageText.Append(' ');
                pageMap.Add(new PageDetail(i, offset, pageText.ToString()));
                offset += pageText.Length;
            }

            return pageMap;
        }

        private IEnumerable<Section> CreateSections(
            IReadOnlyList<PageDetail> pageMap, string blobName)
        {
            const int MaxSectionLength = 1_000;
            const int SentenceSearchLimit = 100;
            const int SectionOverlap = 100;

            var sentenceEndings = new[] { '.', '!', '?' };
            var wordBreaks = new[] { ',', ';', ':', ' ', '(', ')', '[', ']', '{', '}', '\t', '\n' };
            var allText = string.Concat(pageMap.Select(p => p.Text));
            var length = allText.Length;
            var start = 0;
            var end = length;

            System.Console.WriteLine($"Splitting {blobName} into sections");

            while (start + SectionOverlap < length)
            {
                var lastWord = -1;
                end = start + MaxSectionLength;

                if (end > length)
                {
                    end = length;
                }
                else
                {
                    // Try to find the end of the sentence
                    while (end < length && (end - start - MaxSectionLength) < SentenceSearchLimit && !sentenceEndings.Contains(allText[end]))
                    {
                        if (wordBreaks.Contains(allText[end]))
                        {
                            lastWord = end;
                        }
                        end++;
                    }

                    if (end < length && !sentenceEndings.Contains(allText[end]) && lastWord > 0)
                    {
                        end = lastWord; // Fall back to at least keeping a whole word
                    }
                }

                if (end < length)
                {
                    end++;
                }

                // Try to find the start of the sentence or at least a whole word boundary
                lastWord = -1;
                while (start > 0 && start > end - MaxSectionLength -
                    (2 * SentenceSearchLimit) && !sentenceEndings.Contains(allText[start]))
                {
                    if (wordBreaks.Contains(allText[start]))
                    {
                        lastWord = start;
                    }
                    start--;
                }

                if (!sentenceEndings.Contains(allText[start]) && lastWord > 0)
                {
                    start = lastWord;
                }
                if (start > 0)
                {
                    start++;
                }

                var sectionText = allText[start..end];

                yield return new Section(
                    Id: MatchInSetRegex().Replace($"{blobName}-{start}", "_").TrimStart('_'),
                    Content: sectionText,
                    SourcePage: BlobNameFromFilePage(blobName, FindPage(pageMap, start)),
                    SourceFile: blobName);

                var lastTableStart = sectionText.LastIndexOf("<table", StringComparison.Ordinal);
                if (lastTableStart > 2 * SentenceSearchLimit && lastTableStart > sectionText.LastIndexOf("</table", StringComparison.Ordinal))
                {
                    // If the section ends with an unclosed table, we need to start the next section with the table.
                    // If table starts inside SentenceSearchLimit, we ignore it, as that will cause an infinite loop for tables longer than MaxSectionLength
                    // If last table starts inside SectionOverlap, keep overlapping

                    System.Console.WriteLine($"""
                        Section ends with unclosed table, starting next section with the
                        table at page {FindPage(pageMap, start)} offset {start} table start {lastTableStart}
                        """);


                    start = Math.Min(end - SectionOverlap, start + lastTableStart);
                }
                else
                {
                    start = end - SectionOverlap;
                }
            }

            if (start + SectionOverlap < end)
            {
                yield return new Section(
                    Id: MatchInSetRegex().Replace($"{blobName}-{start}", "_").TrimStart('_'),
                    Content: allText[start..end],
                    SourcePage: BlobNameFromFilePage(blobName, FindPage(pageMap, start)),
                    SourceFile: blobName);
            }
        }

        private static string BlobNameFromFilePage(string blobName, int page = 0) => blobName;

        private static int FindPage(IReadOnlyList<PageDetail> pageMap, int offset)
        {
            var length = pageMap.Count;
            for (var i = 0; i < length - 1; i++)
            {
                if (offset >= pageMap[i].Offset && offset < pageMap[i + 1].Offset)
                {
                    return i;
                }
            }

            return length - 1;
        }

        private static string TableToHtml(DocumentTable table)
        {
            var tableHtml = new StringBuilder("<table>");
            var rows = new List<DocumentTableCell>[table.RowCount];
            for (int i = 0; i < table.RowCount; i++)
            {
                rows[i] =
                [
                    .. table.Cells.Where(c => c.RowIndex == i)
                                .OrderBy(c => c.ColumnIndex)
,
            ];
            }

            foreach (var rowCells in rows)
            {
                tableHtml.Append("<tr>");
                foreach (DocumentTableCell cell in rowCells)
                {
                    var tag = (cell.Kind == "columnHeader" || cell.Kind == "rowHeader") ? "th" : "td";
                    var cellSpans = string.Empty;
                    if (cell.ColumnSpan > 1)
                    {
                        cellSpans += $" colSpan='{cell.ColumnSpan}'";
                    }

                    if (cell.RowSpan > 1)
                    {
                        cellSpans += $" rowSpan='{cell.RowSpan}'";
                    }

                    tableHtml.AppendFormat(
                        "<{0}{1}>{2}</{0}>", tag, cellSpans, WebUtility.HtmlEncode(cell.Content));
                }

                tableHtml.Append("</tr>");
            }

            tableHtml.Append("</table>");

            return tableHtml.ToString();
        }

        private async Task IndexSectionsAsync(IEnumerable<Section> sections, string azureSearchIndex)
        {
            var iteration = 0;
            var batch = new IndexDocumentsBatch<SearchDocument>();

            var openAiKey = _configuration["AzureOpenAI:ApiKey"];
            var openAiEndpoint = _configuration["AzureOpenAI:Endpoint"];
            var model = _configuration["AzureOpenAI:EMBEDDING_DEPLOYMENT"];
            AzureOpenAIClient openAIClient;
            if (useAzureKeys)
            {
                openAIClient = new AzureOpenAIClient(
                  new Uri(openAiEndpoint),
                  new AzureKeyCredential(openAiKey));
            }
            else
            {
                openAIClient = new AzureOpenAIClient(
                  new Uri(openAiEndpoint),
                  _defaultAzureCredential);
            }

            var azureSearchServiceEndpoint = _configuration["AzureAISearch:Endpoint"];
            var azureSearchApiKey = _configuration["AzureAISearch:ApiKey"];


            SearchClient searchClient;
            if (useAzureKeys)
            {
                searchClient = new SearchClient(
                                        new Uri(azureSearchServiceEndpoint), azureSearchIndex, new AzureKeyCredential(azureSearchApiKey));
            }
            else
            {
                searchClient = new SearchClient(
                                        new Uri(azureSearchServiceEndpoint), azureSearchIndex, _defaultAzureCredential);
            }

            var embeddingClient = openAIClient.GetEmbeddingClient(model);

            foreach (var section in sections)
            {
                // var embeddings = await openAIClient.GetEmbeddingsAsync(new Azure.AI.OpenAI.EmbeddingsOptions(embeddingModelName, [section.Content.Replace('\r', ' ')]));
                var embeddings = await embeddingClient.GenerateEmbeddingAsync(section.Content.Replace('\r', ' '));


                // var embedding = embeddings.Value.Data.FirstOrDefault()?.Embedding.ToArray() ?? [];
                ReadOnlyMemory<float> embedding = embeddings.Value.ToFloats().ToArray();

                batch.Actions.Add(new IndexDocumentsAction<SearchDocument>(
                    IndexActionType.MergeOrUpload,
                    new SearchDocument
                    {
                        ["id"] = section.Id,
                        ["content"] = section.Content,
                        ["category"] = section.Category,
                        ["sourcepage"] = section.SourcePage,
                        ["sourcefile"] = section.SourceFile,
                        ["embedding"] = embedding,
                    }));

                iteration++;
                if (iteration % 1_000 is 0)
                {
                    // Every one thousand documents, batch create.
                    IndexDocumentsResult result = await searchClient.IndexDocumentsAsync(batch);
                    int succeeded = result.Results.Count(r => r.Succeeded);

                    System.Console.WriteLine($"""
                        Indexed {batch.Actions.Count} sections, {succeeded} succeeded
                        """);


                    batch = new();
                }
            }

            if (batch is { Actions.Count: > 0 })
            {
                // Any remaining documents, batch create.
                IndexDocumentsResult result = await searchClient.IndexDocumentsAsync(batch);
                int succeeded = result.Results.Count(r => r.Succeeded);

                var message = $"Indexed {batch.Actions.Count} sections, {succeeded} succeeded";
                System.Console.WriteLine(message);

            }
        }


        private async Task<SupportingContentRecord[]> QueryDocumentsAsync(
             string query,
             string searchIndex,
             CancellationToken cancellationToken = default
             )
        {

            SearchClient searchClient;
            var azureSearchServiceEndpoint = _configuration["AzureAISearch:Endpoint"];
            var azureSearchApiKey = _configuration["AzureAISearch:ApiKey"];

            if (useAzureKeys)
            {
                searchClient = new SearchClient(
                    new Uri(azureSearchServiceEndpoint), searchIndex, new AzureKeyCredential(azureSearchApiKey));
            }
            else
            {
                searchClient = new SearchClient(
                    new Uri(azureSearchServiceEndpoint), searchIndex, _defaultAzureCredential);
            }


            var documentContents = string.Empty;
            var top = 3;
            var useSemanticRanker = false;
            var useSemanticCaptions = false;

            SearchOptions searchOptions = useSemanticRanker
                ? new SearchOptions
                {
                    // Filter = filter,
                    QueryType = SearchQueryType.Semantic,
                    SemanticSearch = new()
                    {
                        SemanticConfigurationName = "default",
                        QueryCaption = new(useSemanticCaptions
                            ? QueryCaptionType.Extractive
                            : QueryCaptionType.None),
                    },
                    // TODO: Find if these options are assignable
                    //QueryLanguage = "en-us",
                    //QuerySpeller = "lexicon",
                    Size = top,
                }
                : new SearchOptions
                {
                    // Filter = filter,
                    Size = top,
                };



            var searchResultResponse = await searchClient.SearchAsync<SearchDocument>(
                query, searchOptions, cancellationToken);
            if (searchResultResponse.Value is null)
            {
                throw new InvalidOperationException("fail to get search result");
            }

            SearchResults<SearchDocument> searchResult = searchResultResponse.Value;

            // Assemble sources here.
            // Example output for each SearchDocument:
            // {
            //   "@search.score": 11.65396,
            //   "id": "Northwind_Standard_Benefits_Details_pdf-60",
            //   "content": "x-ray, lab, or imaging service, you will likely be responsible for paying a copayment or coinsurance. The exact amount you will be required to pay will depend on the type of service you receive. You can use the Northwind app or website to look up the cost of a particular service before you receive it.\nIn some cases, the Northwind Standard plan may exclude certain diagnostic x-ray, lab, and imaging services. For example, the plan does not cover any services related to cosmetic treatments or procedures. Additionally, the plan does not cover any services for which no diagnosis is provided.\nIt’s important to note that the Northwind Standard plan does not cover any services related to emergency care. This includes diagnostic x-ray, lab, and imaging services that are needed to diagnose an emergency condition. If you have an emergency condition, you will need to seek care at an emergency room or urgent care facility.\nFinally, if you receive diagnostic x-ray, lab, or imaging services from an out-of-network provider, you may be required to pay the full cost of the service. To ensure that you are receiving services from an in-network provider, you can use the Northwind provider search ",
            //   "category": null,
            //   "sourcepage": "Northwind_Standard_Benefits_Details-24.pdf",
            //   "sourcefile": "Northwind_Standard_Benefits_Details.pdf"
            // }
            var sb = new List<SupportingContentRecord>();
            foreach (var doc in searchResult.GetResults())
            {
                doc.Document.TryGetValue("sourcepage", out var sourcePageValue);
                string? contentValue;
                try
                {
                    if (useSemanticCaptions)
                    {
                        var docs = doc.SemanticSearch.Captions.Select(c => c.Text);
                        contentValue = string.Join(" . ", docs);
                    }
                    else
                    {
                        doc.Document.TryGetValue("content", out var value);
                        contentValue = (string)value;
                    }
                }
                catch (ArgumentNullException)
                {
                    contentValue = null;
                }

                if (sourcePageValue is string sourcePage && contentValue is string content)
                {
                    content = content.Replace('\r', ' ').Replace('\n', ' ');
                    sb.Add(new SupportingContentRecord(sourcePage, content));
                }
            }

            return [.. sb];
        }

        [HttpPost]
        public async Task<IActionResult> TestExcelToJson(IFormCollection data)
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



            using var workbook = new XLWorkbook(file.OpenReadStream());
            var worksheet = workbook.Worksheet(1);  // read first worksheet


            var dataTable = new DataTable();

            bool firstRow = true;
            foreach (var row in worksheet.RowsUsed())
            {
                if (firstRow)
                {
                    foreach (var cell in row.Cells())
                    {

                        // if column name already exists, append a number to it
                        var columnName = cell.GetValue<string>();
                        if (dataTable.Columns.Contains(columnName))
                        {
                            int count = 1;
                            string newColumnName;
                            do
                            {
                                newColumnName = $"{columnName}_{count}";
                                count++;
                            } while (dataTable.Columns.Contains(newColumnName));
                            columnName = newColumnName;
                        }


                        dataTable.Columns.Add(cell.GetValue<string>());


                    }
                    firstRow = false;
                }
                else
                {
                    var dataRow = dataTable.NewRow();
                    int colIndex = 0;
                    foreach (var cell in row.Cells(1, dataTable.Columns.Count))
                    {
                        dataRow[colIndex] = cell.GetValue<string>();
                        colIndex++;
                    }
                    dataTable.Rows.Add(dataRow);
                }
            }

            var list = new List<Dictionary<string, object>>();

            foreach (DataRow row in dataTable.Rows)
            {
                var dict = new Dictionary<string, object>();
                foreach (DataColumn col in dataTable.Columns)
                {
                    dict[col.ColumnName] = row[col];
                }
                list.Add(dict);
            }

            // insert items to cosmos db
            var cosmosUrl = _configuration["CosmosDB:AccountEndpoint"];

            CosmosClient cosmosClient;


            cosmosClient = new CosmosClient(cosmosUrl, _defaultAzureCredential, new CosmosClientOptions
            {
                ConnectionMode = ConnectionMode.Gateway,
            });

            if (cosmosClient is null)
            {
                return StatusCode(500, new { status = "error", message = "Failed to create Cosmos DB client" });
            }





            var container = cosmosClient.GetDatabase("SampleDb").GetContainer("persons");


            var tempList = list.Take(2).ToList();

            foreach (var item in tempList)
            {
                // Assuming each item has a unique "id" field
                if (item.ContainsKey("Unique ID"))
                {
                    var id = item["Unique ID"].ToString();
                    item["id"] = id; // Ensure the item has an "id" field for Cosmos DB
                    if (!string.IsNullOrEmpty(id))
                    {
                        await container.UpsertItemAsync(item, new PartitionKey(id));
                    }
                }
            }





            return Ok(new
            {
                status = "success",
                message = "Excel file converted to JSON successfully",
                data = list
            });


        }



    }




}