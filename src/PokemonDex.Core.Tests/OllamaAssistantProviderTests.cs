using System.Net;
using System.Text;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Models;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

public class OllamaAssistantProviderTests
{
    private static readonly ChatMessage[] Msg =
    {
        ChatMessage.User("妙蛙种子的属性是什么？")
    };

    private static OllamaAssistantProvider NewProvider(FakeHttpMessageHandler handler, string? baseUrl = "http://127.0.0.1:11434")
        => new(baseUrl, new HttpClient(handler));

    [Fact]
    public async Task IsAvailable_TagsOk_ReturnsTrue()
    {
        var handler = new FakeHttpMessageHandler
        {
            Responder = _ => FakeHttpMessageHandler.Json("{\"models\":[]}")
        };
        var provider = NewProvider(handler);

        Assert.True(await provider.IsAvailableAsync());
        Assert.Single(handler.RequestedUrls, u => u.EndsWith("/api/tags"));
    }

    [Fact]
    public async Task IsAvailable_Offline_ReturnsFalse()
    {
        var handler = new FakeHttpMessageHandler { ThrowOnSend = true };
        var provider = NewProvider(handler);

        Assert.False(await provider.IsAvailableAsync());
    }

    [Fact]
    public async Task IsAvailable_NonSuccess_ReturnsFalse()
    {
        var handler = new FakeHttpMessageHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        };
        var provider = NewProvider(handler);
        Assert.False(await provider.IsAvailableAsync());
    }

    [Fact]
    public async Task GetModels_ParsesTags()
    {
        var json =
            """
            {
              "models": [
                { "name": "llama3:8b", "size": 4660000000, "modified_at": "2026-01-02T03:04:05.123Z" },
                { "name": "qwen2.5:3b", "size": 1980000000, "modified_at": "2026-02-03T00:00:00Z" },
                { "name": "bad-model" }
              ]
            }
            """;
        var handler = new FakeHttpMessageHandler
        {
            Responder = _ => FakeHttpMessageHandler.Json(json)
        };
        var provider = NewProvider(handler);

        var models = await provider.GetModelsAsync();
        Assert.Equal(2, models.Count);
        Assert.Equal("llama3:8b", models[0].Name);
        Assert.Equal(4660000000L, models[0].Size);
        Assert.NotNull(models[0].ModifiedAt);
        Assert.Equal("qwen2.5:3b", models[1].Name);
    }

    [Fact]
    public async Task GetModels_Offline_ReturnsEmpty()
    {
        var handler = new FakeHttpMessageHandler { ThrowOnSend = true };
        var provider = NewProvider(handler);
        Assert.Empty(await provider.GetModelsAsync());
    }

    [Fact]
    public async Task ChatStream_ParsesNdjson()
    {
        var ndjson = string.Join("\n",
            "{\"message\":{\"role\":\"assistant\",\"content\":\"妙蛙种子\"},\"done\":false}",
            "{\"message\":{\"role\":\"assistant\",\"content\":\"是草\"},\"done\":false}",
            "{\"message\":{\"role\":\"assistant\",\"content\":\"属性。\"},\"done\":false}",
            "{\"message\":{\"role\":\"assistant\",\"content\":\"\"},\"done\":true}",
            "");
        var handler = new FakeHttpMessageHandler
        {
            Responder = req =>
                req.RequestUri!.AbsolutePath.EndsWith("/api/chat")
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(ndjson, Encoding.UTF8, "application/json")
                    }
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
        };
        var provider = NewProvider(handler);

        var sb = new StringBuilder();
        var doneSeen = false;
        await foreach (var chunk in provider.ChatStreamAsync(Msg, "qwen2.5:3b"))
        {
            sb.Append(chunk.Content);
            if (chunk.Done) doneSeen = true;
        }

        Assert.Equal("妙蛙种子是草属性。", sb.ToString());
        Assert.True(doneSeen);
    }

    [Fact]
    public async Task ChatAsync_Offline_ReturnsFallback()
    {
        var handler = new FakeHttpMessageHandler { ThrowOnSend = true };
        var provider = NewProvider(handler);

        var reply = await provider.ChatAsync(Msg, "qwen2.5:3b");
        Assert.False(reply.Success);
        Assert.False(string.IsNullOrEmpty(reply.Error));
    }

    [Fact]
    public async Task ChatStream_UsesModelProvider_WhenModelNull()
    {
        var ndjson = "{\"message\":{\"content\":\"你好\"},\"done\":true}\n";
        var handler = new FakeHttpMessageHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ndjson, Encoding.UTF8, "application/json")
            }
        };
        var provider = new OllamaAssistantProvider("http://127.0.0.1:11434", new HttpClient(handler), () => "my-model");

        var sb = new StringBuilder();
        await foreach (var chunk in provider.ChatStreamAsync(Msg, model: null))
            sb.Append(chunk.Content);

        Assert.Equal("你好", sb.ToString());
    }

    [Fact]
    public async Task NullProvider_ReturnsFallback()
    {
        var provider = new NullAssistantProvider();

        Assert.False(await provider.IsAvailableAsync());
        Assert.Empty(await provider.GetModelsAsync());

        var reply = await provider.ChatAsync(Msg, "qwen2.5:3b");
        Assert.False(reply.Success);
        Assert.Contains("Ollama", reply.Content);
    }
}
