using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Off path: one direct-children search, same arguments, same list.
/// A saved "on" still behaves as off until the deeper search exists.
/// </summary>
public sealed class SubfolderSearchDecoratorTests
{
    [Fact]
    public async Task Off_PassesThroughOneDirectSearch_SameListAndQuery()
    {
        var hit = new SearchResult("a.pdf", @"C:\pdfs\a.pdf", false);
        var inner = new RecordingSearch { Results = new[] { hit } };
        var decorator = new SubfolderSearchDecorator(inner, new SubfolderSearchOptions());
        using var cts = new CancellationTokenSource();

        var results = await decorator.SearchAsync(@"C:\pdfs", "invoice", 20, cts.Token);

        Assert.Equal(1, inner.Calls);
        Assert.Equal(0, inner.PreparedCalls);
        Assert.Equal(@"C:\pdfs", inner.Folder);
        Assert.Equal("invoice", inner.Text);
        Assert.Equal(20, inner.MaxResults);
        Assert.Equal(cts.Token, inner.Token);
        Assert.Same(inner.Results, results);
        Assert.Equal("", results[0].RelativeDir);
        Assert.Equal(
            "parent:\"C:\\pdfs\\\" invoice",
            EverythingQueryBuilder.Build(inner.Folder!, inner.Text!));
    }

    [Fact]
    public async Task StoredOn_FindsTheDeeperFileAfterDirectHits()
    {
        string file = Path.Combine(Path.GetTempPath(), "ets-subfolder-on-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file,
                "{\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":1,\"subfolders\":{\"include\":true,\"share\":0.5}}");
            var settings = SearchSettings.Load(file);
            Assert.True(settings.Subfolders.IncludeSubfolders);

            var hit = new SearchResult("a.pdf", @"C:\pdfs\a.pdf", false);
            var deeper = new SearchResult("finder.pdf", @"C:\pdfs\recent\new\finder.pdf", false);
            var inner = new RecordingSearch
            {
                Results = new[] { hit },
                Prepared = new[] { hit, deeper },
            };
            var decorator = new SubfolderSearchDecorator(inner, settings.Subfolders);

            var results = await decorator.SearchAsync(@"C:\pdfs", "recent finder", 20, CancellationToken.None);

            Assert.Equal(1, inner.Calls);
            Assert.Equal(1, inner.PreparedCalls);
            Assert.Equal(@"C:\pdfs", inner.Folder);
            Assert.Equal("recent finder", inner.Text);
            Assert.Contains("a.pdf", results.Select(r => r.Name));
            Assert.Contains("finder.pdf", results.Select(r => r.Name));
            int directAt = IndexOf(results, "a.pdf");
            int deeperAt = IndexOf(results, "finder.pdf");
            Assert.True(directAt < deeperAt);
            Assert.Equal(@"recent\new\", results[deeperAt].RelativeDir);
            Assert.Equal(1, results.Count(r => r.Name == "a.pdf"));
        }
        finally
        {
            try { File.Delete(file); } catch { }
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(50)]
    public async Task Off_ForwardsTheResultLimitUnchanged(int maxResults)
    {
        var inner = new RecordingSearch();
        var decorator = new SubfolderSearchDecorator(inner, new SubfolderSearchOptions());

        await decorator.SearchAsync(@"C:\pdfs", "a", maxResults, CancellationToken.None);

        Assert.Equal(1, inner.Calls);
        Assert.Equal(maxResults, inner.MaxResults);
    }

    [Fact]
    public async Task Off_EmptyList_PassesThrough()
    {
        var inner = new RecordingSearch { Results = Array.Empty<SearchResult>() };
        var decorator = new SubfolderSearchDecorator(inner, new SubfolderSearchOptions());

        var results = await decorator.SearchAsync(@"C:\pdfs", "missing", 20, CancellationToken.None);

        Assert.Same(inner.Results, results);
        Assert.Empty(results);
    }

    [Fact]
    public async Task Off_EmptyText_DoesNotInventANewError()
    {
        var inner = new RecordingSearch
        {
            Error = new ArgumentException("Query text must be non-empty.", "text"),
        };
        var decorator = new SubfolderSearchDecorator(inner, new SubfolderSearchOptions());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            decorator.SearchAsync(@"C:\pdfs", "   ", 20, CancellationToken.None));

        Assert.Same(inner.Error, ex);
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task Off_CancelledToken_IsTheSameCancellation()
    {
        var inner = new RecordingSearch { HonorCancellation = true };
        var decorator = new SubfolderSearchDecorator(inner, new SubfolderSearchOptions());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            decorator.SearchAsync(@"C:\pdfs", "invoice", 20, cts.Token));

        Assert.Equal(cts.Token, inner.Token);
    }

    [Fact]
    public void NullCollaborators_ThrowArgumentNull()
    {
        var inner = new RecordingSearch();
        Assert.Throws<ArgumentNullException>(() => new SubfolderSearchDecorator(null!, new SubfolderSearchOptions()));
        Assert.Throws<ArgumentNullException>(() => new SubfolderSearchDecorator(inner, null!));
    }

    [Fact]
    public async Task On_DeeperNameDoesNotJumpAboveADirectHit()
    {
        var direct = new SearchResult("zzz.pdf", @"C:\pdfs\zzz.pdf", false);
        var deeper = new SearchResult("aaa.pdf", @"C:\pdfs\recent\aaa.pdf", false);
        var inner = new RecordingSearch
        {
            Results = new[] { direct },
            Prepared = new[] { deeper, direct },
        };
        var options = new SubfolderSearchOptions { IncludeSubfolders = true };
        var decorator = new SubfolderSearchDecorator(inner, options);

        var results = await decorator.SearchAsync(@"C:\pdfs", "a", 20, CancellationToken.None);

        Assert.Equal("zzz.pdf", results[0].Name);
        Assert.Equal("", results[0].RelativeDir);
        Assert.Equal("aaa.pdf", results[1].Name);
        Assert.Equal(@"recent\", results[1].RelativeDir);
    }

    [Fact]
    public async Task On_DeeperFailure_ReturnsDirectHits()
    {
        var direct = new SearchResult("a.pdf", @"C:\pdfs\a.pdf", false);
        var inner = new RecordingSearch
        {
            Results = new[] { direct },
            PreparedError = new TimeoutException(),
        };
        var options = new SubfolderSearchOptions { IncludeSubfolders = true };
        var decorator = new SubfolderSearchDecorator(inner, options);

        var results = await decorator.SearchAsync(@"C:\pdfs", "a", 20, CancellationToken.None);

        Assert.Equal(1, inner.PreparedCalls);
        Assert.Same(inner.Results, results);
        Assert.Equal("a.pdf", results[0].Name);
    }

    [Fact]
    public async Task On_DeeperFailure_WithNoDirectHits_Rethrows()
    {
        // No direct rows: swallowing would show "No match found" for a
        // subfolder half that never ran; the orchestrator needs the exception.
        var inner = new RecordingSearch
        {
            Results = Array.Empty<SearchResult>(),
            PreparedError = new TimeoutException(),
        };
        var options = new SubfolderSearchOptions { IncludeSubfolders = true };
        var decorator = new SubfolderSearchDecorator(inner, options);

        await Assert.ThrowsAsync<TimeoutException>(() =>
            decorator.SearchAsync(@"C:\pdfs", "a", 20, CancellationToken.None));

        Assert.Equal(1, inner.PreparedCalls);
    }

    [Fact]
    public async Task On_UnexpectedDeeperShape_ReturnsDirectHits()
    {
        var direct = new SearchResult("a.pdf", @"C:\pdfs\a.pdf", false);
        var inner = new RecordingSearch
        {
            Results = new[] { direct },
            ReturnNullPrepared = true,
        };
        var options = new SubfolderSearchOptions { IncludeSubfolders = true };
        var decorator = new SubfolderSearchDecorator(inner, options);

        var results = await decorator.SearchAsync(@"C:\pdfs", "a", 20, CancellationToken.None);

        Assert.Equal(1, inner.PreparedCalls);
        Assert.Equal("a.pdf", results[0].Name);
        Assert.Single(results);
    }

    [Fact]
    public async Task On_CancelledDuringDeeperSearch_DoesNotReturnAStaleList()
    {
        var direct = new SearchResult("a.pdf", @"C:\pdfs\a.pdf", false);
        var inner = new RecordingSearch
        {
            Results = new[] { direct },
            Prepared = new[] { new SearchResult("finder.pdf", @"C:\pdfs\recent\finder.pdf", false) },
            CancelDuringPrepared = true,
        };
        var options = new SubfolderSearchOptions { IncludeSubfolders = true };
        var decorator = new SubfolderSearchDecorator(inner, options);
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            decorator.SearchAsync(@"C:\pdfs", "finder", 20, cts.Token));
    }

    [Fact]
    public async Task On_EmptyText_DoesNotInventANewError()
    {
        var inner = new RecordingSearch
        {
            Error = new ArgumentException("Query text must be non-empty.", "text"),
        };
        var options = new SubfolderSearchOptions { IncludeSubfolders = true };
        var decorator = new SubfolderSearchDecorator(inner, options);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            decorator.SearchAsync(@"C:\pdfs", "   ", 20, CancellationToken.None));

        Assert.Same(inner.Error, ex);
        Assert.Equal(0, inner.PreparedCalls);
    }

    [Fact]
    public async Task On_PreparedQuery_IsTheRecursiveScope_NotAParentScope()
    {
        var inner = new RecordingSearch();
        var options = new SubfolderSearchOptions { IncludeSubfolders = true };
        var decorator = new SubfolderSearchDecorator(inner, options);

        await decorator.SearchAsync(@"C:\My Documents", "file[1] café", 20, CancellationToken.None);

        Assert.Equal(
            SubfolderQueryBuilder.Build(@"C:\My Documents", "file[1] café"),
            inner.PreparedQuery);
        Assert.False(inner.PreparedQuery!.StartsWith("parent:", StringComparison.Ordinal));
        Assert.False(inner.PreparedMatchPath);
    }

    [Theory]
    [InlineData(20, 0.5, 20)]
    [InlineData(21, 0.5, 21)]
    [InlineData(25, 0.5, 25)]
    public async Task On_DirectSearchUsesTheReservedSlotCount(int maxResults, double share, int directCap)
    {
        var inner = new RecordingSearch();
        var options = new SubfolderSearchOptions
        {
            IncludeSubfolders = true,
            SubfolderShare = share,
        };
        var decorator = new SubfolderSearchDecorator(inner, options);

        await decorator.SearchAsync(@"C:\pdfs", "a", maxResults, CancellationToken.None);

        Assert.Equal(directCap, inner.MaxResults);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothKindWords_DoNotSearch(bool include)
    {
        var inner = new RecordingSearch
        {
            Results = new[] { new SearchResult("a.pdf", @"C:\pdfs\a.pdf", false) },
        };
        var decorator = new SubfolderSearchDecorator(
            inner, new SubfolderSearchOptions { IncludeSubfolders = include });

        var results = await decorator.SearchAsync(
            @"C:\pdfs",
            SearchKindWords.Folder + " " + SearchKindWords.File,
            20,
            CancellationToken.None);

        Assert.Empty(results);
        Assert.Equal(0, inner.Calls);
        Assert.Equal(0, inner.PreparedCalls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task On_KindWord_KeepsOnlyThatKind_DirectAndDeeper(bool folders)
    {
        string word = folders ? SearchKindWords.Folder : SearchKindWords.File;
        var directFolder = new SearchResult("Docs", @"C:\pdfs\Docs", true);
        var directFile = new SearchResult("notes.txt", @"C:\pdfs\notes.txt", false);
        var deeperFolder = new SearchResult("Old", @"C:\pdfs\archive\Old", true);
        var deeperFile = new SearchResult("old.txt", @"C:\pdfs\archive\old.txt", false);
        var inner = new RecordingSearch
        {
            Results = new[] { directFolder, directFile },
            Prepared = new[] { directFolder, directFile, deeperFolder, deeperFile },
        };
        var decorator = new SubfolderSearchDecorator(
            inner, new SubfolderSearchOptions { IncludeSubfolders = true });

        var results = await decorator.SearchAsync(@"C:\pdfs", word, 20, CancellationToken.None);

        Assert.Equal(1, inner.Calls);
        Assert.Equal(1, inner.PreparedCalls);
        Assert.Equal(SubfolderQueryBuilder.Build(@"C:\pdfs", word), inner.PreparedQuery);
        Assert.All(results, row => Assert.Equal(folders, row.IsFolder));
        Assert.Contains(results, row => row.Name == (folders ? "Docs" : "notes.txt"));
        Assert.Contains(results, row => row.Name == (folders ? "Old" : "old.txt"));
        if (folders)
            Assert.Equal(@"archive\", results.Single(row => row.Name == "Old").RelativeDir);
        else
            Assert.Equal(@"archive\", results.Single(row => row.Name == "old.txt").RelativeDir);
    }

    [Fact]
    public async Task Off_KindWord_FiltersTheDirectList()
    {
        var inner = new RecordingSearch
        {
            Results = new[]
            {
                new SearchResult("Docs", @"C:\pdfs\Docs", true),
                new SearchResult("notes.txt", @"C:\pdfs\notes.txt", false),
            },
        };
        var decorator = new SubfolderSearchDecorator(inner, new SubfolderSearchOptions());

        var results = await decorator.SearchAsync(
            @"C:\pdfs", SearchKindWords.Folder, 20, CancellationToken.None);

        Assert.Equal(1, inner.Calls);
        Assert.Equal(0, inner.PreparedCalls);
        Assert.Equal("Docs", Assert.Single(results).Name);
    }

    [Fact]
    public async Task DirectConflict_DoesNotAskTheInnerService()
    {
        var inner = new RecordingSearch();
        var decorator = new SubfolderSearchDecorator(inner, new SubfolderSearchOptions());
        string text = SearchKindWords.Folder + SearchKindWords.File;

        Assert.Empty(await decorator.SearchDirectAsync(@"C:\pdfs", text, 20, CancellationToken.None));
        Assert.Empty(await decorator.SearchDirectTypedAsync(
            @"C:\pdfs", text, 20, "<ext:pdf|folder:>", CancellationToken.None));
        Assert.Equal(0, inner.Calls);
    }

    [Fact]
    public async Task PreparedQuery_IsForwardedThroughTheInterface_NotTheDefaultThrow()
    {
        // The composed service is what the whole-disk folder Global Search holds.
        // Without a pass-through the interface default throws
        // NotSupportedException and Global Search claims Everything is down on
        // every query (proven live 2026-11-12). Call through ISearchService to
        // pin the exact dispatch Global Search uses.
        var hit = new SearchResult("Docs", @"C:\Docs", true);
        var inner = new RecordingSearch { Prepared = new[] { hit } };
        ISearchService decorator = new SubfolderSearchDecorator(inner, new SubfolderSearchOptions());
        using var cts = new CancellationTokenSource();

        IReadOnlyList<SearchResult> rows = await decorator.QueryCandidatesAsync(
            "\"docs\" folder:", 50, matchPath: false, cts.Token);

        Assert.Equal(1, inner.PreparedCalls);
        Assert.Equal("\"docs\" folder:", inner.PreparedQuery);
        Assert.False(inner.PreparedMatchPath);
        Assert.Equal(cts.Token, inner.Token);
        Assert.Same(inner.Prepared, rows);
    }

    private static int IndexOf(IReadOnlyList<SearchResult> results, string name)
    {
        for (int i = 0; i < results.Count; i++)
        {
            if (results[i].Name == name)
                return i;
        }
        return -1;
    }

    private sealed class RecordingSearch : ISearchService
    {
        public int Calls;
        public int PreparedCalls;
        public string? Folder;
        public string? Text;
        public string? PreparedQuery;
        public int MaxResults;
        public bool? PreparedMatchPath;
        public CancellationToken Token;
        public IReadOnlyList<SearchResult> Results = Array.Empty<SearchResult>();
        public IReadOnlyList<SearchResult>? Prepared;
        public Exception? Error;
        public Exception? PreparedError;
        public bool HonorCancellation;
        public bool CancelDuringPrepared;
        public bool ReturnNullPrepared;

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            Calls++;
            Folder = folder;
            Text = text;
            MaxResults = maxResults;
            Token = cancellationToken;
            if (HonorCancellation)
                cancellationToken.ThrowIfCancellationRequested();
            if (Error != null)
                return Task.FromException<IReadOnlyList<SearchResult>>(Error);
            return Task.FromResult(Results);
        }

        public Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
            string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken)
        {
            PreparedCalls++;
            PreparedQuery = preparedQuery;
            PreparedMatchPath = matchPath;
            Token = cancellationToken;
            if (CancelDuringPrepared)
                throw new OperationCanceledException(cancellationToken);
            if (ReturnNullPrepared)
                return Task.FromResult<IReadOnlyList<SearchResult>>(null!);
            cancellationToken.ThrowIfCancellationRequested();
            if (PreparedError != null)
                return Task.FromException<IReadOnlyList<SearchResult>>(PreparedError);
            return Task.FromResult(Prepared ?? Array.Empty<SearchResult>());
        }
    }
}
