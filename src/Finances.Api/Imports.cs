using System.ComponentModel;
using System.Globalization;
using System.Security.Claims;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Finances.Api;

internal sealed record ImportResponse(
    Guid Id, string Status, DateTimeOffset UploadedAt, int? RowsRead, int? Added, int? Skipped, string? Reason, int TotalErrors);

internal sealed record ImportDetailResponse(
    Guid Id,
    string Status,
    DateTimeOffset UploadedAt,
    int? RowsRead,
    int? Added,
    int? Skipped,
    string? Reason,
    int TotalErrors,
    [property: Description("The first 100. The row is the line number in the file.")] IReadOnlyList<RowError> Errors);

internal static class Imports
{
    private const int MaxFileSize = 5 * 1024 * 1024;
    // Leaves room for the options and the form headers.
    private const int MaxRequestSize = MaxFileSize + (64 * 1024);
    private const int MaxColumnNameLength = 200;
    private const int MaxHeaderRow = 1000;

    private static readonly HashSet<string> Fields = new(StringComparer.OrdinalIgnoreCase)
    {
        "file", "dateColumn", "descriptionColumn", "amountColumn", "outflowColumn", "inflowColumn",
        "dateFormat", "delimiter", "decimalSeparator", "headerRow", "invertSign",
    };

    // OpenAPI does not pick up the description of form fields, so it goes in the one of the operation.
    private const string FormFields =
        """
        - `file`: the CSV, up to 5 MB and 10,000 rows, in UTF-8 or Windows-1252.
        - `dateColumn`: name of the column with the date.
        - `descriptionColumn`: name of the column with the description.
        - `amountColumn`: name of the column with the amount, if there is only one.
        - `outflowColumn`: name of the column with the money going out, if there are two.
        - `inflowColumn`: name of the column with the money coming in, if there are two.
        - `dateFormat`: YYYY-MM-DD, DD/MM/YYYY, DD-MM-YYYY, DD.MM.YYYY or MM/DD/YYYY.
        - `delimiter`: between columns: comma, semicolon or tab.
        - `decimalSeparator`: comma or dot.
        - `headerRow`: number of the row with the column names. Defaults to 1.
        - `invertSign`: true if the statement shows purchases as positive. Defaults to false.
        """;

    public static void MapImports(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/accounts/{accountId:guid}/imports")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("", UploadAsync)
            .WithSummary("Imports a CSV statement")
            .WithDescription(
                "It is processed in the background: get the result from the address in the Location header. "
                + "If a row is invalid, none is imported. Transactions already in the account are skipped. "
                + "Form fields:\n\n"
                + FormFields)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            // The session travels in a header, not in a cookie: another site cannot send requests on behalf of the person.
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestSize))
            // All in memory: the file does not go through a temporary folder.
            .WithFormOptions(bufferBody: false, memoryBufferThreshold: MaxRequestSize);

        group.MapGet("", ListAsync)
            .WithSummary("Lists the imports of an account")
            .WithDescription("From newest to oldest.");

        group.MapGet("/{importId:guid}", GetAsync)
            .WithSummary("Shows an import and its errors")
            .WithDescription("The status is pending, completed or failed.");
    }

    private static async Task<Results<Accepted<ImportResponse>, ValidationProblem, ProblemHttpResult>> UploadAsync(
        Guid accountId,
        IFormFile? file,
        [FromForm] string? dateColumn,
        [FromForm] string? descriptionColumn,
        [FromForm] string? amountColumn,
        [FromForm] string? outflowColumn,
        [FromForm] string? inflowColumn,
        [FromForm] string? dateFormat,
        [FromForm] string? delimiter,
        [FromForm] string? decimalSeparator,
        [FromForm] string? headerRow,
        [FromForm] string? invertSign,
        HttpRequest request,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        ImportWorker worker,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (file?.Length > MaxFileSize)
        {
            return TypedResults.Problem("The file is over 5 MB.", statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        var errors = new Dictionary<string, string[]>();
        if (file is null)
        {
            errors["file"] = ["The file is missing."];
        }

        ValidateColumns(
            errors,
            ("dateColumn", dateColumn),
            ("descriptionColumn", descriptionColumn),
            ("amountColumn", amountColumn),
            ("outflowColumn", outflowColumn),
            ("inflowColumn", inflowColumn));
        ValidateOption(errors, "dateFormat", dateFormat, ReadingOptions.DateFormats);
        ValidateOption(errors, "delimiter", delimiter, ReadingOptions.Delimiters);
        ValidateOption(errors, "decimalSeparator", decimalSeparator, ReadingOptions.DecimalSeparators);

        var row = 1;
        if (headerRow is not null
            && (!int.TryParse(headerRow, NumberStyles.None, CultureInfo.InvariantCulture, out row) || row is < 1 or > MaxHeaderRow))
        {
            errors["headerRow"] = [$"It must be a number between 1 and {MaxHeaderRow}."];
        }

        if (invertSign is not (null or "true" or "false"))
        {
            errors["invertSign"] = ["It must be true or false."];
        }
        else if (invertSign == "true" && amountColumn is null && outflowColumn is not null)
        {
            errors["invertSign"] = ["It is only used with a single amount column."];
        }

        ValidateFieldNames(errors, await request.ReadFormAsync(cancellationToken));
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (!await db.AccountsOf(principal).AnyAsync(account => account.Id == accountId, cancellationToken))
        {
            return Accounts.NotFound();
        }

        var content = new byte[file!.Length];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadExactlyAsync(content, cancellationToken);
        }

        var import = new StatementImport(
            Guid.CreateVersion7(),
            accountId,
            clock.GetUtcNow(),
            new ReadingOptions(
                dateColumn!, descriptionColumn!, amountColumn, outflowColumn, inflowColumn,
                dateFormat!, delimiter!, decimalSeparator!, row, invertSign == "true"),
            content);
        db.Imports.Add(import);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
        })
        {
            // The account was deleted between the query and the insert.
            return Accounts.NotFound();
        }

        worker.Notify();
        return TypedResults.Accepted(
            $"/accounts/{accountId}/imports/{import.Id}",
            new ImportResponse(import.Id, import.Status, import.UploadedAt, null, null, null, null, 0));
    }

    private static async Task<Results<Ok<List<ImportResponse>>, ProblemHttpResult>> ListAsync(
        Guid accountId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.AccountsOf(principal).AnyAsync(account => account.Id == accountId, cancellationToken))
        {
            return Accounts.NotFound();
        }

        return TypedResults.Ok(await db.Imports
            .Where(item => item.AccountId == accountId)
            .OrderByDescending(item => item.UploadedAt).ThenByDescending(item => item.Id)
            .Select(item => new ImportResponse(
                item.Id, item.Status, item.UploadedAt, item.RowsRead, item.Added, item.RowsRead - item.Added, item.Reason, item.TotalErrors))
            .ToListAsync(cancellationToken));
    }

    private static async Task<Results<Ok<ImportDetailResponse>, ProblemHttpResult>> GetAsync(
        Guid accountId, Guid importId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        var ownAccounts = db.AccountsOf(principal);
        var detail = await db.Imports
            .Where(item => item.Id == importId && item.AccountId == accountId && ownAccounts.Any(account => account.Id == item.AccountId))
            .Select(item => new ImportDetailResponse(
                item.Id, item.Status, item.UploadedAt, item.RowsRead, item.Added, item.RowsRead - item.Added, item.Reason, item.TotalErrors, item.Errors))
            .SingleOrDefaultAsync(cancellationToken);
        return detail is null ? Accounts.NotFound() : TypedResults.Ok(detail);
    }

    /// <summary>A misspelled or repeated field is rejected: ignoring it would change the result without notice.</summary>
    private static void ValidateFieldNames(Dictionary<string, string[]> errors, IFormCollection form)
    {
        var occurrences = form.Select(field => (field.Key, field.Value.Count))
            .Concat(form.Files.CountBy(file => file.Name, StringComparer.OrdinalIgnoreCase).Select(file => (file.Key, file.Value)));
        foreach (var (field, count) in occurrences)
        {
            if (form.Files.Any(file => file.Name == field) && !field.Equals("file", StringComparison.OrdinalIgnoreCase))
            {
                errors[field] = ["The field must be text, not a file."];
            }
            else if (!Fields.Contains(field))
            {
                errors[field] = ["The field does not exist."];
            }
            else if (count > 1)
            {
                errors[field] = ["The field is repeated."];
            }
        }
    }

    private static void ValidateColumns(
        Dictionary<string, string[]> errors,
        (string Field, string? Name) date,
        (string Field, string? Name) description,
        (string Field, string? Name) amount,
        (string Field, string? Name) outflow,
        (string Field, string? Name) inflow)
    {
        var hasTwo = outflow.Name is not null || inflow.Name is not null;
        if (hasTwo && amount.Name is not null)
        {
            errors[amount.Field] = ["Give the amount column, or the outflow and inflow columns, but not both."];
            hasTwo = false;
        }

        var used = new HashSet<string>();
        foreach (var (field, name) in hasTwo ? new[] { date, description, outflow, inflow } : [date, description, amount])
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                errors[field] = ["The column name is missing."];
            }
            else if (name.Length > MaxColumnNameLength || name.Any(char.IsControl))
            {
                errors[field] = ["The column name is not valid."];
            }
            else if (!used.Add(name.Trim()))
            {
                errors[field] = ["That column is already assigned to another value."];
            }
        }
    }

    private static void ValidateOption(
        Dictionary<string, string[]> errors, string field, string? value, IReadOnlyDictionary<string, string> options)
    {
        if (value is null || !options.ContainsKey(value))
        {
            errors[field] = [$"It must be one of these options: {string.Join(", ", options.Keys)}."];
        }
    }
}
