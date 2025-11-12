using CommandLine;
using FlattenFolder.Console;
using FlattenFolder.Processors;
using Microsoft.Extensions.Logging;

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder
        .AddFilter("Microsoft", LogLevel.Warning)
        .AddFilter("System", LogLevel.Warning)
        .AddFilter("NonHostConsoleApp.Program", LogLevel.Debug)
        .AddConsole();
});
ILogger logger = loggerFactory.CreateLogger<Program>();

Console.WriteLine("Flatten Folder Console App");
var results = Parser.Default.ParseArguments<Options>(args).MapResult(o => ExecuteFlattening(o), errors => HandleErrors(errors));

if (results < 0)
{
    Console.Error.WriteLine("Flatten Folder Console App ended with errors, check the logs for more details.");
    Environment.ExitCode = results;
}

int ExecuteFlattening(Options o)
{
    // Validate and sanitize paths
    if (!ValidatePaths(o.SourceFolderPath, o.DestinationFolderPath, logger))
    {
        return -1;
    }

    logger.LogDebug($"Source folder path: {o.SourceFolderPath}");
    logger.LogDebug($"Destination folder path: {o.DestinationFolderPath}");
    logger.LogDebug($"File extensions: {o.FileExtensions}");
    logger.LogDebug($"Image extensions: {o.ImageExtensions}");
    logger.LogDebug($"Video extensions: {o.VideoExtensions}");
    logger.LogDebug($"Office document extensions: {o.OfficeDocumentExtensions}");
    logger.LogDebug($"Audio extensions: {o.AudioExtensions}");

    if (string.IsNullOrEmpty(o.FileExtensions)
        && !o.ImageExtensions
        && !o.VideoExtensions
        && !o.OfficeDocumentExtensions
        && !o.AudioExtensions)
    {
        logger.LogError("No file extensions provided to search for.");
        return -1;
    }
    
    List<string> extensions = GetFileExtensions(o);
    
    // Validate and sanitize file extensions
    if (!ValidateFileExtensions(extensions, logger))
    {
        return -1;
    }

    logger.LogDebug("Starting at " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
    try
    {
        // Escape regex special characters in extensions to prevent ReDoS
        var escapedExtensions = extensions.Select(ext => System.Text.RegularExpressions.Regex.Escape(ext)).ToList();
        var fileDataList = FileDiscovery.DeduppedRootFolderFileSearch(o.SourceFolderPath, $@"\.({string.Join("|", escapedExtensions)})$", SearchOption.AllDirectories);

        var duplicates = fileDataList.Where(f => f.Value.Count > 1);
        logger.LogDebug($"Total duplicate files found is {duplicates.Count()}.");

        foreach (var duplicate in duplicates)
        {
            if (duplicate.Value.Count > 1)
            {
                logger.LogDebug($"Duplicate found: {String.Join(", ", duplicate.Value.Select(f => f.Name).ToList())}");
                foreach (var file in duplicate.Value)
                {
                    logger.LogDebug($" - {file.Path}");
                }
            }
        }
        var filesToCopy = fileDataList.Select(x => x.Value.FirstOrDefault()).ToList();
        var filesNotCopied = FileCopy.CopyFilesToFolder(filesToCopy, o.DestinationFolderPath, true);
        logger.LogDebug("Completed at " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        logger.LogDebug($"Total files not copied {filesNotCopied.Count()}.");
        logger.LogDebug($"Total files copied {filesToCopy.Count() - filesNotCopied.Count()}.");

        foreach (var file in filesNotCopied)
        {
            logger.LogDebug($" - {file.Path}");
        }

        return 1;
    }
    catch (UnauthorizedAccessException ex)
    {
        logger.LogError("Access denied: {0}", ex.Message);
        return -1;
    }
    catch (DirectoryNotFoundException ex)
    {
        logger.LogError("Directory not found: {0}", ex.Message);
        return -1;
    }
    catch (IOException ex)
    {
        logger.LogError("I/O error occurred: {0}", ex.Message);
        return -1;
    }
    catch (Exception ex)
    {
        logger.LogError("An error occurred: {0}", ex.Message);
        return -1;
    }
}

bool ValidatePaths(string sourcePath, string destinationPath, ILogger logger)
{
    try
    {
        // Check for null or empty paths
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            logger.LogError("Source path cannot be null or empty.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            logger.LogError("Destination path cannot be null or empty.");
            return false;
        }

        // Get full paths to resolve any relative paths and prevent path traversal
        string fullSourcePath;
        string fullDestinationPath;
        
        try
        {
            fullSourcePath = Path.GetFullPath(sourcePath);
            fullDestinationPath = Path.GetFullPath(destinationPath);
        }
        catch (Exception ex)
        {
            logger.LogError($"Invalid path format: {ex.Message}");
            return false;
        }

        // Verify source directory exists
        if (!Directory.Exists(fullSourcePath))
        {
            logger.LogError($"Source directory does not exist: {fullSourcePath}");
            return false;
        }

        // Check if source and destination are the same
        if (string.Equals(fullSourcePath, fullDestinationPath, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError("Source and destination paths cannot be the same.");
            return false;
        }

        // Check if destination is a subdirectory of source (could cause infinite loops)
        if (fullDestinationPath.StartsWith(fullSourcePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError("Destination cannot be a subdirectory of source.");
            return false;
        }

        // Validate paths don't contain invalid characters
        if (fullSourcePath.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
            fullDestinationPath.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            logger.LogError("Paths contain invalid characters.");
            return false;
        }

        return true;
    }
    catch (Exception ex)
    {
        logger.LogError($"Error validating paths: {ex.Message}");
        return false;
    }
}

bool ValidateFileExtensions(List<string> extensions, ILogger logger)
{
    if (extensions == null || extensions.Count == 0)
    {
        logger.LogError("No file extensions provided.");
        return false;
    }

    // Validate each extension
    foreach (var ext in extensions)
    {
        if (string.IsNullOrWhiteSpace(ext))
        {
            logger.LogError("File extension cannot be null or empty.");
            return false;
        }

        // Remove leading dot if present
        var cleanExt = ext.TrimStart('.');
        
        // Check for invalid characters in extensions
        if (cleanExt.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            logger.LogError($"File extension contains invalid characters: {ext}");
            return false;
        }

        // Prevent excessively long extensions (potential DoS)
        if (cleanExt.Length > 20)
        {
            logger.LogError($"File extension is too long: {ext}");
            return false;
        }
    }

    // Limit total number of extensions to prevent DoS
    if (extensions.Count > 100)
    {
        logger.LogError("Too many file extensions specified (maximum 100).");
        return false;
    }

    return true;
}

int HandleErrors(IEnumerable<Error> errors)
{
    var result = -2;
    logger.LogError("Total number of errors in the command line{0}", errors.Count());
    foreach (var error in errors)
    {
        logger.LogError("Error: {0}", error.Tag);
    }
    if (errors.Any(x => x is HelpRequestedError || x is VersionRequestedError))
        result = -1;
    logger.LogError("Exit code {0}", result);
    return result;
}

List<string> GetFileExtensions(Options o)
{
    List<string> extensions = new List<string>();
    if (!string.IsNullOrEmpty(o.FileExtensions))
    {
        // Split and clean extensions, removing leading dots
        var userExtensions = o.FileExtensions.Split([',', '|'], StringSplitOptions.RemoveEmptyEntries)
            .Select(e => e.Trim().TrimStart('.'))
            .Where(e => !string.IsNullOrWhiteSpace(e));
        extensions.AddRange(userExtensions);
    }
    if (o.ImageExtensions)
    {
        extensions.AddRange(FlattenFolder.Enums.FileExtensions.ImageExtensions);
    }
    if (o.VideoExtensions)
    {
        extensions.AddRange(FlattenFolder.Enums.FileExtensions.VideoExtensions);
    }
    if (o.OfficeDocumentExtensions)
    {
        extensions.AddRange(FlattenFolder.Enums.FileExtensions.OfficeDocumentExtensions);
    }
    if (o.AudioExtensions)
    {
        extensions.AddRange(FlattenFolder.Enums.FileExtensions.AudioExtensions);
    }
    return extensions;
}