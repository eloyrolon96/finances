using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class ImportsTests(Postgres postgres)
{
    private const string January = "Date,Text,Amount\n2027-01-10,Café,-2.50\n2027-01-10,Café,-2.50\n2027-01-20,Salary,1000\n";

    [Fact]
    public async Task A_valid_statement_is_imported_in_the_background()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync(currency: "DKK");
        var csv = "Bank;;\nBogført;Tekst;Beløb\n31.01.2027;\"Køb; æøå\";-1.234,56\n01.02.2027;Løn;10\n";

        var (status, body) = await UploadAsync(alice, account, csv, With(
            ("dateColumn", "Bogført"), ("descriptionColumn", "Tekst"), ("amountColumn", "Beløb"),
            ("dateFormat", "DD.MM.YYYY"), ("delimiter", "semicolon"), ("decimalSeparator", "comma"), ("headerRow", "2")));

        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Equal("pending", body.GetProperty("status").GetString());
        await AssertResultAsync(alice, account, body, rowsRead: 2, added: 2, skipped: 0);
        var transactions = await GetTransactionsAsync(alice, account);
        Assert.Equal(["2027-02-01 10.00 DKK Løn", "2027-01-31 -1234.56 DKK Køb; æøå"], transactions);
    }

    [Fact]
    public async Task Outflow_and_inflow_columns_and_the_inverted_sign_are_honored()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var bank = await alice.CreateAccountAsync();
        var card = await alice.CreateAccountAsync(type: "card");

        await ImportAsync(alice, bank, "Date,Text,Debit,Credit\n2027-01-02,Payment,5,\n2027-01-01,Refund,0.00,7\n", With(
            ("amountColumn", null), ("outflowColumn", "Debit"), ("inflowColumn", "Credit")));
        await ImportAsync(alice, card, "Date,Text,Amount\n2027-01-02,Purchase,5\n", With(("invertSign", "true")));

        Assert.Equal(["2027-01-02 -5.00 EUR Payment", "2027-01-01 7.00 EUR Refund"], await GetTransactionsAsync(alice, bank));
        Assert.Equal(["2027-01-02 -5.00 EUR Purchase"], await GetTransactionsAsync(alice, card));
    }

    [Fact]
    public async Task Importing_twice_or_with_overlapping_periods_does_not_duplicate()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var other = await alice.CreateAccountAsync();

        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, January), 3, 3, 0);
        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, January), 3, 0, 3);
        // The second statement has a third equal coffee and a new transaction.
        var overlapping = January + "2027-01-10,Café,-2.5\n2027-02-01,Rent,-500\n";
        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, overlapping), 5, 2, 3);
        // Other accounts have no effect.
        await AssertResultAsync(alice, other, await UploadValidAsync(alice, other, January), 3, 3, 0);

        Assert.Equal(5, (await GetTransactionsAsync(alice, account)).Length);
    }

    [Fact]
    public async Task Recognizes_manual_corrected_and_deleted_transactions()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        await alice.CreateTransactionAsync(account, """{"date":"2027-01-20","amount":1000,"description":"Salary"}""");

        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, January), 3, 2, 1);

        var coffees = (await alice.ReadAsync($"{account}/transactions?to=2027-01-10")).GetProperty("transactions");
        var corrected = $"{account}/transactions/{coffees[0].GetProperty("id").GetString()}";
        await alice.SendAsync("PUT", corrected, """{"date":"2026-12-01","amount":-3,"description":"Café with Bob"}""");
        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, January), 3, 0, 3);
        Assert.Equal("Café with Bob", (await alice.ReadAsync(corrected)).GetProperty("description").GetString());

        await alice.SendAsync("DELETE", $"{account}/transactions/{coffees[1].GetProperty("id").GetString()}");
        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, January), 3, 1, 2);
    }

    [Fact]
    public async Task Also_compares_with_the_current_data_of_a_corrected_import()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        const string provisional = "Date,Text,Amount\n2027-01-02,PENDING PMT,-5\n";
        const string settled = "Date,Text,Amount\n2027-01-02,Café,-5\n";
        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, provisional), 1, 1, 0);
        await UpdateSingleAsync(alice, account, "Café");

        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, settled), 1, 0, 1);
        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, provisional), 1, 0, 1);
    }

    [Fact]
    public async Task A_recognized_manual_transaction_is_not_duplicated_after_a_correction()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        await alice.CreateTransactionAsync(account, """{"date":"2027-01-02","amount":-5,"description":"Café"}""");
        const string csv = "Date,Text,Amount\n2027-01-02,Café,-5\n";
        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, csv), 1, 0, 1);
        await UpdateSingleAsync(alice, account, "Café with Bob");

        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, csv), 1, 0, 1);
        Assert.Equal(["2027-01-02 -5.00 EUR Café with Bob"], await GetTransactionsAsync(alice, account));
    }

    [Fact]
    public async Task Simultaneous_imports_do_not_duplicate()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        await using var second = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var fromSecond = second.ClientWith(await api.GetTokenAsync("alice@example.com"));
        var account = await alice.CreateAccountAsync();

        var uploads = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(number => UploadValidAsync(number % 2 == 0 ? alice : fromSecond, account, January)));
        var results = await Task.WhenAll(uploads.Select(upload => WaitAsync(alice, account, upload)));

        Assert.Equal(3, results.Sum(result => result.GetProperty("added").GetInt32()));
        Assert.Equal(3, (await GetTransactionsAsync(alice, account)).Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_interrupted_import_resumes_without_duplicating(bool restartApi)
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        var api = new TestApi(connectionString);
        try
        {
            using var alice = await api.SignInAsAsync("alice@example.com");
            var token = await api.GetTokenAsync("alice@example.com");
            var account = await alice.CreateAccountAsync();
            JsonElement upload;
            await using (var saveBlock = await BlockSavingAsync(connectionString))
            {
                upload = await UploadValidAsync(alice, account, January);
                await WaitForBlockAsync(connectionString);
                Assert.Equal("pending", (await ReadImportAsync(alice, account, upload)).GetProperty("status").GetString());
                if (restartApi)
                {
                    await api.DisposeAsync();
                    api = new TestApi(connectionString);
                }
                else
                {
                    // Closes the processing connection in the middle of the database transaction.
                    await RunAsync(connectionString, $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE {BlockedSessions}");
                }
            }

            using var after = api.ClientWith(token);
            await AssertResultAsync(after, account, upload, 3, 3, 0);
            Assert.Equal(3, (await GetTransactionsAsync(after, account)).Length);
        }
        finally
        {
            await api.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_transient_database_lock_is_retried_instead_of_failing()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        // The database stops the wait, but the connection stays alive.
        await using var api = new TestApi(
            new NpgsqlConnectionStringBuilder(connectionString) { Options = "-c lock_timeout=500" }.ConnectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        JsonElement upload;
        await using (var saveBlock = await BlockSavingAsync(connectionString))
        {
            upload = await UploadValidAsync(alice, account, January);
            await WaitForBlockAsync(connectionString);
            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.Equal("pending", (await ReadImportAsync(alice, account, upload)).GetProperty("status").GetString());
        }

        await AssertResultAsync(alice, account, upload, 3, 3, 0);
    }

    [Fact]
    public async Task An_invalid_row_prevents_importing_the_whole_file()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();

        var failed = await ImportAsync(alice, account, January + "2027-02-30,,0\n", With());

        Assert.Equal("failed", failed.GetProperty("status").GetString());
        Assert.Equal(3, failed.GetProperty("totalErrors").GetInt32());
        Assert.Equal(
            ["5 amount", "5 date", "5 description"],
            failed.GetProperty("errors").EnumerateArray().Select(error => $"{error.GetProperty("row")} {error.GetProperty("field")}").Order());
        Assert.All(failed.GetProperty("errors").EnumerateArray(), error => Assert.NotEmpty(error.GetProperty("reason").GetString()!));
        Assert.Empty(await GetTransactionsAsync(alice, account));
    }

    [Fact]
    public async Task A_file_without_the_given_column_fails_with_the_reason()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();

        var failed = await ImportAsync(alice, account, January, With(("dateColumn", "Other")));

        Assert.Equal("failed", failed.GetProperty("status").GetString());
        Assert.Contains("dateColumn", failed.GetProperty("reason").GetString());
        Assert.Equal("failed", (await ImportAsync(alice, account, "", With())).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Ten_thousand_rows_are_imported_and_one_more_fails()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var csv = "Date,Text,Amount\n" + string.Concat(Enumerable.Range(0, 10_000).Select(number => $"2027-01-01,Purchase {number},-1\n"));

        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, csv), 10_000, 10_000, 0);
        await AssertResultAsync(alice, account, await UploadValidAsync(alice, account, csv), 10_000, 0, 10_000);

        var exceeded = await ImportAsync(alice, account, csv + "2027-01-01,One more,-1\n", With());
        Assert.Equal("failed", exceeded.GetProperty("status").GetString());
        Assert.Contains("10000", exceeded.GetProperty("reason").GetString());
    }

    public static TheoryData<string, string?, string> InvalidOptions => new()
    {
        { "dateColumn", null, "dateColumn" },
        { "dateColumn", " ", "dateColumn" },
        { "dateColumn", "a\0b", "dateColumn" },
        { "descriptionColumn", null, "descriptionColumn" },
        { "descriptionColumn", "Date", "descriptionColumn" },
        { "amountColumn", null, "amountColumn" },
        { "amountColumn", " Text ", "amountColumn" },
        { "outflowColumn", "Debit", "amountColumn" },
        { "dateFormat", null, "dateFormat" },
        { "dateFormat", "DD/MM/YY", "dateFormat" },
        { "delimiter", ";", "delimiter" },
        { "decimalSeparator", null, "decimalSeparator" },
        { "headerRow", "0", "headerRow" },
        { "headerRow", "x", "headerRow" },
        { "invertSign", "maybe", "invertSign" },
        { "invertSgn", "true", "invertSgn" },
    };

    [Theory]
    [MemberData(nameof(InvalidOptions))]
    public async Task An_invalid_option_returns_400_and_does_not_create_the_import(string field, string? value, string expected)
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();

        var (status, body) = await UploadAsync(alice, account, January, With((field, value)));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal([expected], Requests.FailedFields(body.GetRawText()));
        Assert.Empty((await alice.ReadAsync($"{account}/imports")).EnumerateArray());
    }

    [Fact]
    public async Task No_file_or_two_incomplete_columns_returns_400()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();

        var withoutFile = await UploadAsync(alice, account, null, With());
        var outflowOnly = await UploadAsync(alice, account, January, With(("amountColumn", null), ("outflowColumn", "Debit")));
        var inverted = await UploadAsync(alice, account, January, With(
            ("amountColumn", null), ("outflowColumn", "Debit"), ("inflowColumn", "Credit"), ("invertSign", "true")));

        using var repeated = new MultipartFormDataContent();
        foreach (var (field, value) in With())
        {
            repeated.Add(new StringContent(value!), field);
        }

        repeated.Add(new StringContent("comma"), "delimiter");
        repeated.Add(new ByteArrayContent([1]), "file", "one.csv");
        repeated.Add(new ByteArrayContent([1]), "file", "two.csv");
        // An option sent as a file is not ignored either.
        repeated.Add(new ByteArrayContent([1]), "invertSign", "three.csv");
        using var repeatedResponse = await alice.PostAsync($"{account}/imports", repeated);
        Assert.Equal(["delimiter", "file", "invertSign"], Requests.FailedFields(await repeatedResponse.Content.ReadAsStringAsync()).Order());

        Assert.Equal(["file"], Requests.FailedFields(withoutFile.Body.GetRawText()));
        Assert.Equal(["inflowColumn"], Requests.FailedFields(outflowOnly.Body.GetRawText()));
        Assert.Equal(["invertSign"], Requests.FailedFields(inverted.Body.GetRawText()));
    }

    [Fact]
    public async Task A_file_over_5_MB_returns_413()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var exact = January.PadRight((5 * 1024 * 1024) - 1, '\n'); // "é" takes two bytes, twice.

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await UploadAsync(alice, account, exact + "\n\n", With())).Status);
        Assert.Empty((await alice.ReadAsync($"{account}/imports")).EnumerateArray());
        Assert.Equal(HttpStatusCode.Accepted, (await UploadAsync(alice, account, exact[..^1], With())).Status);
    }

    [Fact]
    public async Task The_list_goes_from_newest_to_oldest()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var first = await ImportAsync(alice, account, January, With());
        api.Clock.Advance(TimeSpan.FromHours(1));
        var second = await ImportAsync(alice, account, "", With());

        var list = (await alice.ReadAsync($"{account}/imports")).EnumerateArray().ToList();

        Assert.Equal([Id(second), Id(first)], list.Select(Id));
        Assert.Equal(["failed", "completed"], list.Select(item => item.GetProperty("status").GetString()));
        Assert.Equal(TimeSpan.FromHours(1), list[0].GetProperty("uploadedAt").GetDateTimeOffset() - list[1].GetProperty("uploadedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Data_of_others_looks_nonexistent()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        var aliceAccount = await alice.CreateAccountAsync();
        var bobAccount = await bob.CreateAccountAsync();
        var import = Id(await ImportAsync(alice, aliceAccount, January, With()));
        var missing = $"/accounts/{Guid.CreateVersion7()}";

        foreach (var (notOwned, nonexistent) in new[]
        {
            ($"{aliceAccount}/imports", $"{missing}/imports"),
            ($"{aliceAccount}/imports/{import}", $"{missing}/imports/{import}"),
            ($"{bobAccount}/imports/{import}", $"{bobAccount}/imports/{Guid.CreateVersion7()}"),
        })
        {
            var response = await bob.SendAsync("GET", notOwned);
            Assert.Equal(HttpStatusCode.NotFound, response.Status);
            Assert.Equal(await bob.SendAsync("GET", nonexistent), response);
        }

        var upload = await UploadAsync(bob, aliceAccount, January, With());
        Assert.Equal(HttpStatusCode.NotFound, upload.Status);
        Assert.Equal((await UploadAsync(bob, missing, January, With())).Body.GetRawText(), upload.Body.GetRawText());
        Assert.Single((await alice.ReadAsync($"{aliceAccount}/imports")).EnumerateArray());
        Assert.Equal(3, (await GetTransactionsAsync(alice, aliceAccount)).Length);
        Assert.Empty((await bob.ReadAsync($"{bobAccount}/imports")).EnumerateArray());
    }

    [Fact]
    public async Task An_account_with_a_pending_import_is_not_deleted()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var empty = await alice.CreateAccountAsync();
        JsonElement upload;
        await using (var saveBlock = await BlockSavingAsync(connectionString))
        {
            upload = await UploadValidAsync(alice, account, January);
            await WaitForBlockAsync(connectionString);
            // Responds right away, without waiting for the import to end.
            Assert.Equal(HttpStatusCode.Conflict, (await alice.SendAsync("DELETE", account).WaitAsync(TimeSpan.FromSeconds(10))).Status);
        }

        await AssertResultAsync(alice, account, upload, 3, 3, 0);
        Assert.Equal(HttpStatusCode.Conflict, (await alice.SendAsync("DELETE", account)).Status);
        Assert.Single((await alice.ReadAsync($"{account}/imports")).EnumerateArray());

        await ImportAsync(alice, empty, "", With());
        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", empty)).Status);
    }

    [Fact]
    public async Task An_import_with_a_temporary_error_goes_after_the_others_and_is_retried()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var (broken, healthy) = (await alice.CreateAccountAsync(), await alice.CreateAccountAsync());
        // Out of memory: worth retrying soon, but it can happen every time with the same file.
        await RunAsync(connectionString, $"""
            CREATE FUNCTION fail() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''broken'' USING ERRCODE = ''53200''; END';
            CREATE TRIGGER fail BEFORE INSERT ON transactions FOR EACH ROW WHEN (NEW.account_id = '{broken[10..]}') EXECUTE FUNCTION fail()
            """);

        var first = await UploadValidAsync(alice, broken, January);
        await AssertResultAsync(alice, healthy, await UploadValidAsync(alice, healthy, January), 3, 3, 0);
        Assert.Equal("pending", (await ReadImportAsync(alice, broken, first)).GetProperty("status").GetString());

        await RunAsync(connectionString, "DROP TRIGGER fail ON transactions");
        await AssertResultAsync(alice, broken, first, 3, 3, 0);
    }

    [Fact]
    public async Task An_unexpected_error_marks_the_import_as_failed_and_does_not_block_the_others()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        await RunAsync(connectionString, $$"""
            INSERT INTO imports (id, account_id, uploaded_at, status, options, content, errors, total_errors)
            VALUES (gen_random_uuid(), '{{account[(account.LastIndexOf('/') + 1)..]}}', '2020-01-01Z', 'pending', '{"DateFormat":"broken"}', 'x', '[]', 0)
            """);

        Assert.Equal("completed", (await ImportAsync(alice, account, January, With())).GetProperty("status").GetString());

        var broken = (await alice.ReadAsync($"{account}/imports"))[1];
        Assert.Equal("failed", broken.GetProperty("status").GetString());
        Assert.Contains("unexpected", broken.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task The_content_is_erased_and_never_reaches_the_logs()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        // Values unique to this test: the PostgreSQL logs are shared with the others.
        const string valid = "Date,Text,Amount,Extra\n2027-01-10,ReservedText,-8765432.10,ReservedNote\n";
        string[] files = [valid, valid, valid + "2027-02-30,ReservedText,8765432.109,ReservedNote\n", valid + "2027-01-10,\"ReservedText,1,ReservedNote\n"];

        foreach (var csv in files)
        {
            await ImportAsync(alice, account, csv, With());
        }

        await UploadAsync(alice, account, valid, With(("dateFormat", "x")));
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        Assert.Equal(4L, await dataSource.CreateCommand("SELECT count(*) FROM imports WHERE content IS NULL").ExecuteScalarAsync());
        Assert.Equal(0L, await dataSource.CreateCommand(
            "SELECT count(*) FROM imports i WHERE i::text ~ 'Reserved|8765432|PrivateFile'").ExecuteScalarAsync());

        var logs = string.Join('\n', api.Logs) + await postgres.GetLogsAsync();
        Assert.Contains("/imports", logs);
        foreach (var privateValue in new[] { "ReservedText", "ReservedNote", "8765432", "PrivateFile" })
        {
            Assert.DoesNotContain(privateValue, logs);
        }
    }

    private static async Task UpdateSingleAsync(HttpClient client, string account, string description)
    {
        var single = Assert.Single((await client.ReadAsync($"{account}/transactions")).GetProperty("transactions").EnumerateArray());
        var json = JsonSerializer.Serialize(new
        {
            date = single.GetProperty("date").GetString(),
            amount = single.GetProperty("amount").GetDecimal(),
            description,
        });
        var path = $"{account}/transactions/{single.GetProperty("id").GetString()}";
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync("PUT", path, json)).Status);
    }

    private const string BlockedSessions = "datname = current_database() AND wait_event_type = 'Lock'";

    private static string Id(JsonElement import) => import.GetProperty("id").GetString()!;

    /// <summary>The usual options, with the requested changes. A null value removes the field.</summary>
    private static Dictionary<string, string?> With(params (string Field, string? Value)[] changes)
    {
        var fields = new Dictionary<string, string?>
        {
            ["dateColumn"] = "Date",
            ["descriptionColumn"] = "Text",
            ["amountColumn"] = "Amount",
            ["dateFormat"] = "YYYY-MM-DD",
            ["delimiter"] = "comma",
            ["decimalSeparator"] = "dot",
        };
        foreach (var (field, value) in changes)
        {
            fields[field] = value;
        }

        return fields;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> UploadAsync(
        HttpClient client, string account, string? csv, Dictionary<string, string?> fields)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (field, value) in fields.Where(field => field.Value is not null))
        {
            form.Add(new StringContent(value!), field);
        }

        if (csv is not null)
        {
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "PrivateFile.csv");
        }

        using var response = await client.PostAsync($"{account}/imports", form);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    private static async Task<JsonElement> UploadValidAsync(HttpClient client, string account, string csv)
    {
        var (status, body) = await UploadAsync(client, account, csv, With());
        Assert.True(status == HttpStatusCode.Accepted, $"{status}: {body}");
        return body;
    }

    private static async Task<JsonElement> ImportAsync(HttpClient client, string account, string csv, Dictionary<string, string?> fields)
    {
        var (status, body) = await UploadAsync(client, account, csv, fields);
        Assert.True(status == HttpStatusCode.Accepted, $"{status}: {body}");
        return await WaitAsync(client, account, body);
    }

    private static Task<JsonElement> ReadImportAsync(HttpClient client, string account, JsonElement import) =>
        client.ReadAsync($"{account}/imports/{Id(import)}");

    private static async Task<JsonElement> WaitAsync(HttpClient client, string account, JsonElement import)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(30); await Task.Delay(50))
        {
            var current = await ReadImportAsync(client, account, import);
            if (current.GetProperty("status").GetString() != "pending")
            {
                return current;
            }
        }

        throw new TimeoutException("The import is still pending.");
    }

    private static async Task AssertResultAsync(
        HttpClient client, string account, JsonElement import, int rowsRead, int added, int skipped)
    {
        var final = await WaitAsync(client, account, import);
        Assert.True(final.GetProperty("status").GetString() == "completed", final.GetRawText());
        Assert.Equal(
            (rowsRead, added, skipped),
            (final.GetProperty("rowsRead").GetInt32(), final.GetProperty("added").GetInt32(), final.GetProperty("skipped").GetInt32()));
    }

    private static async Task<string[]> GetTransactionsAsync(HttpClient client, string account) =>
        [.. (await client.ReadAsync($"{account}/transactions?pageSize=100")).GetProperty("transactions").EnumerateArray().Select(transaction =>
            $"{transaction.GetProperty("date")} {transaction.GetProperty("amount").GetRawText()} {transaction.GetProperty("currency")} {transaction.GetProperty("description")}")];

    /// <summary>Prevents saving transactions until released, to stop an import halfway.</summary>
    private static async Task<NpgsqlConnection> BlockSavingAsync(string connectionString)
    {
        // Without pooling: closing the connection releases the lock.
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("BEGIN; LOCK TABLE transactions IN SHARE MODE", connection);
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    private static async Task WaitForBlockAsync(string connectionString)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(15); await Task.Delay(50))
        {
            if (await dataSource.CreateCommand($"SELECT count(*) FROM pg_stat_activity WHERE {BlockedSessions}").ExecuteScalarAsync() is > 0L)
            {
                return;
            }
        }

        throw new TimeoutException("The import did not get to save transactions.");
    }

    private static async Task RunAsync(string connectionString, string sql)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await dataSource.CreateCommand(sql).ExecuteNonQueryAsync();
    }

    private async Task<TestApi> CreateApiAsync() => new(await postgres.CreateMigratedDatabaseAsync());
}
