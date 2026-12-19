// Tests for inline completion in the ST editor (internal#587, #611): the pure parts of TcAgent.exe complete
// (src/CompletionCore.cs) - the model catalog, the files kept from the llama.cpp archive, the model paths, the command line
// of llama-server and the /infill body.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public sealed class CompletionCoreTests
{
    [Fact]
    public void Catalog_has_base_models_with_sha256_and_the_file_names_the_editor_expects()
    {
        Assert.Equal(new[] { "0.5b", "1.5b", "3b", "7b" }, CompletionCore.Models.Select(m => m.Name));
        foreach (var m in CompletionCore.Models)
        {
            Assert.Matches("^[0-9a-f]{64}$", m.Sha256);
            Assert.DoesNotContain("instruct", m.File, StringComparison.OrdinalIgnoreCase);
            // vsbridge/CompletionHost.ModelPath builds the file name from the model name this way
            Assert.Equal($"qwen2.5-coder-{m.Name}-q8_0.gguf", m.File);
            Assert.StartsWith("https://huggingface.co/ggml-org/", CompletionCore.ModelUrl(m));
        }
        Assert.NotNull(CompletionCore.FindModel(CompletionCore.DefaultModel));
        Assert.Equal("3b", CompletionCore.FindModel("3B")!.Name);
        Assert.Null(CompletionCore.FindModel("13b"));
    }

    [Fact]
    public void Server_archive_keeps_the_server_its_libraries_and_licences_only()
    {
        Assert.Equal("llama-server.exe", CompletionCore.ServerTarget("llama-server.exe"));
        Assert.Equal("ggml-vulkan.dll", CompletionCore.ServerTarget("ggml-vulkan.dll"));
        Assert.Equal("LICENSE-LLVM-OpenMP", CompletionCore.ServerTarget("LICENSE-LLVM-OpenMP"));
        Assert.Null(CompletionCore.ServerTarget("llama-cli.exe"));
        Assert.Null(CompletionCore.ServerTarget("llama-quantize.exe"));
        Assert.Null(CompletionCore.ServerTarget("sub/"));
        Assert.Null(CompletionCore.ServerTarget("../evil.dll"));
        Assert.Matches("^[0-9a-f]{64}$", CompletionCore.ServerSha256);
        Assert.Contains(CompletionCore.ServerBuild, CompletionCore.ServerUrl);
        Assert.EndsWith("-bin-win-vulkan-x64.zip", CompletionCore.ServerUrl);
    }

    [Fact]
    public void Model_path_from_a_name_or_an_own_file()
    {
        var dir = Path.Combine("C:", "m");
        Assert.Equal(Path.Combine(dir, "qwen2.5-coder-1.5b-q8_0.gguf"), CompletionCore.ModelPath("", dir));
        Assert.Equal(Path.Combine(dir, "qwen2.5-coder-7b-q8_0.gguf"), CompletionCore.ModelPath("7b", dir));
        Assert.Equal(Path.Combine(dir, "own.gguf"), CompletionCore.ModelPath("own.gguf", dir));
        Assert.Null(CompletionCore.ModelPath("unknown", dir));
    }

    [Fact]
    public void Server_listens_on_localhost_with_a_key_and_uses_the_cpu_when_asked()
    {
        var gpu = CompletionCore.ServerArguments(@"C:\models\a b.gguf", 50123, "k1", true, 4);
        Assert.Contains("--host 127.0.0.1", gpu);
        Assert.Contains("--port 50123", gpu);
        Assert.Contains("--api-key k1", gpu);
        Assert.Contains("\"C:\\models\\a b.gguf\"", gpu);
        Assert.Contains("-ngl all", gpu);
        Assert.Contains("--no-webui", gpu);
        var cpu = CompletionCore.ServerArguments("m.gguf", 1, null, false, 4);
        Assert.Contains("--device none", cpu);
        Assert.DoesNotContain("--api-key", cpu);
        Assert.Equal(2, CompletionCore.Threads(1));
        Assert.Equal(8, CompletionCore.Threads(64));
    }

    [Fact]
    public void Infill_body_has_prefix_suffix_extra_and_limits()
    {
        var b = CompletionCore.InfillBody("IF x THEN\n  ", "\nEND_IF", new[] { ("decl.st", "VAR x : BOOL; END_VAR"), ("empty", " ") }, 64, 0.1);
        Assert.Equal("IF x THEN\n  ", (string)b["input_prefix"]!);
        Assert.Equal("\nEND_IF", (string)b["input_suffix"]!);
        Assert.Single(b["input_extra"]!.AsArray());
        Assert.Equal(64, (int)b["n_predict"]!);
        Assert.True((bool)b["cache_prompt"]!);
        Assert.Equal(500, (int)b["t_max_predict_ms"]!);
        Assert.Equal(240, CompletionCore.KeepMinutes("999"));
        Assert.Null(CompletionCore.KeepMinutes("-1"));
    }
}
