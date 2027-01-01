using System.Text.Json;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>Importing fields from a file (IO-07): one request reads it, a second one sends it again with what to import.</summary>
internal static class ImportEndpoints
{
    /// <summary>The file, and what was chosen of it.</summary>
    private const long MaximumBodySize = FieldImport.MaximumFileSize + 4_000_000;

    private const int MaximumFileNameLength = 200;

    public static void MapImportEndpoints(this RouteGroupBuilder api)
    {
        var import = api.MapGroup("/import").WithTags("Import").WithMetadata(new WebApiEndpoints.BodySizeLimit(MaximumBodySize));

        import.MapPost("read", async Task<Results<Ok<ImportPreviewInfo>, JsonHttpResult<ApiError>>> (HttpContext context, FieldImport fields) =>
        {
            if (await ReadFormAsync(context) is not { } form || await FileOfAsync(form, context) is not { } data)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            try
            {
                return TypedResults.Ok(ImportPreviewInfo.From(await fields.ReadAsync(WebApiFarm.GetId(context), data, context.RequestAborted)));
            }
            catch (ImportFileException exception)
            {
                return ProblemOf(exception);
            }
        })
            .Accepts<ImportFileRequest>("multipart/form-data")
            .ProducesProblems(StatusCodes.Status400BadRequest);

        import.MapPost("", async Task<Results<Ok<ImportedInfo>, JsonHttpResult<ApiError>>> (HttpContext context, FieldImport fields) =>
        {
            if (await ReadFormAsync(context) is not { } form || await FileOfAsync(form, context) is not { } data
                || ChoicesOf(form) is not { } choices || FileNameOf(form) is not { } fileName)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            try
            {
                var result = await fields.ImportAsync(WebApiFarm.GetAccess(context), fileName, data, choices, context.RequestAborted);
                return result.Imported
                    ? TypedResults.Ok(new ImportedInfo([.. result.FieldIds]))
                    : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }
            catch (ImportFileException exception)
            {
                return ProblemOf(exception);
            }
        })
            .Accepts<ImportRequest>("multipart/form-data")
            .ProducesProblems(StatusCodes.Status400BadRequest);
    }

    private static JsonHttpResult<ApiError> ProblemOf(ImportFileException exception)
    {
        var code = exception.Problem switch
        {
            ImportProblem.PartMissing => ProblemCode.ImportPartMissing,
            ImportProblem.SeveralFiles => ProblemCode.ImportSeveralFiles,
            ImportProblem.UnsupportedCoordinateSystem => ProblemCode.ImportCoordinateSystem,
            ImportProblem.NoAreas => ProblemCode.ImportNoAreas,
            ImportProblem.TooLarge => ProblemCode.ImportTooLarge,
            _ => ProblemCode.ImportNotReadable,
        };
        return TypedResults.Json(new ApiError(code, Detail: exception.Detail), statusCode: StatusCodes.Status400BadRequest);
    }

    /// <summary>The form, or null if it cannot be read. It is kept in memory: the request is not larger than the limit.</summary>
    private static async Task<IFormCollection?> ReadFormAsync(HttpContext context)
    {
        if (!context.Request.HasFormContentType)
        {
            return null;
        }

        try
        {
            return await context.Request.ReadFormAsync(
                new FormOptions { MemoryBufferThreshold = (int)MaximumBodySize, MultipartBodyLengthLimit = MaximumBodySize },
                context.RequestAborted);
        }
        catch (Exception exception) when (exception is InvalidDataException
            // The form ends too early. A request that is too large is an IOException too, and has its own answer.
            or (IOException and not BadHttpRequestException))
        {
            return null;
        }
    }

    private static async Task<byte[]?> FileOfAsync(IFormCollection form, HttpContext context)
    {
        if (form.Files.GetFile("file") is not { } file)
        {
            return null;
        }

        using var data = new MemoryStream((int)file.Length);
        await file.CopyToAsync(data, context.RequestAborted);
        return data.ToArray();
    }

    /// <summary>The name of the file without a folder, for display.</summary>
    private static string? FileNameOf(IFormCollection form)
    {
        var name = form.Files.GetFile("file")!.FileName;
        name = string.Concat(name[(name.LastIndexOfAny(['/', '\\']) + 1)..].Where(character => !char.IsControl(character))).Trim();
        return name.Length == 0 ? null : name.Length > MaximumFileNameLength ? name[..MaximumFileNameLength] : name;
    }

    private static ImportChoice[]? ChoicesOf(IFormCollection form)
    {
        try
        {
            var choices = JsonSerializer.Deserialize<ImportChoice?[]>(form["fields"].ToString(), JsonSerializerOptions.Web);
            return choices is null || choices.Contains(null) ? null : [.. choices.OfType<ImportChoice>()];
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed record ImportFileRequest(IFormFile File);

/// <summary><c>Fields</c> is a JSON list of what to import, each with <c>row</c>, <c>part</c> and <c>name</c>.</summary>
public sealed record ImportRequest(IFormFile File, string Fields);

/// <summary>The fields an import created, in the order they were chosen.</summary>
public sealed record ImportedInfo(Guid[] FieldIds);

/// <summary>
/// What a file contains. <c>Datum</c> is set if its positions can differ from those of a receiver by about 1 m or more.
/// </summary>
public sealed record ImportPreviewInfo(string Format, string[] Columns, ImportAreaInfo[] Areas, ImportFaultInfo[] Faults, string? Datum)
{
    public static ImportPreviewInfo From(ImportPreview preview) => new(
        preview.Format,
        [.. preview.File.Columns],
        [.. preview.Areas.Select(area => new ImportAreaInfo(
            area.Area.Row,
            area.Area.Part,
            area.Area.Parts,
            [.. area.Area.Values],
            BoundaryInfo.From(area.Area.Boundary)!,
            area.Size,
            area.IsTiny,
            area.SameAs,
            area.Existing is { } field ? new ExistingFieldInfo(field.Id, field.Name) : null))],
        [.. preview.File.Faults.Select(fault => new ImportFaultInfo(fault.Row, fault.Kind))],
        preview.File.Datum);
}

/// <summary>
/// An area that can become a field. <c>Tiny</c>: a part of a shape that is probably left over from drawing. <c>SameAs</c>: the
/// index of an earlier area with the same boundary. <c>Existing</c>: a field of the farm with the same boundary.
/// </summary>
public sealed record ImportAreaInfo(
    int Row,
    int Part,
    int Parts,
    string[] Values,
    BoundaryInfo Boundary,
    double Area,
    bool Tiny,
    int? SameAs,
    ExistingFieldInfo? Existing);

public sealed record ExistingFieldInfo(Guid Id, string Name);

/// <summary>A row of the file that cannot be imported.</summary>
public sealed record ImportFaultInfo(int Row, ImportFaultKind Kind);
