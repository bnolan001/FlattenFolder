using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace FlattenFolder.Processors
{
    public static class FileDiscovery
    {
        // Maximum file size to hash (500 MB) - prevents memory exhaustion
        private const long MaxFileSizeForHashing = 500 * 1024 * 1024;

        /// <summary>
        /// Searches the <c>folderPath</c> for files that match the <c>regex</c> and returns a dictionary
        /// of file paths and file info.
        /// </summary>
        /// <param name="folderPath"></param>
        /// <param name="regex"></param>
        /// <param name="searchOption"></param>
        public static void RootFolderFileSearch(string folderPath, string regex, SearchOption searchOption)
        {
            var files = Directory.GetFiles(folderPath, "*.*", searchOption);
            var filteredFiles = files.Where(f => Regex.IsMatch(f.ToLower(), regex));
            var fileDataList = new Dictionary<string, List<Models.FileInfo>>();
            foreach (var filePath in filteredFiles)
            {
                Console.WriteLine(filePath);
                var fileName = Path.GetFileName(filePath);

                var fileInfo = new Models.FileInfo
                {
                    Name = fileName,
                    Hash = null,
                    Extension = Path.GetExtension(fileName),
                    Path = filePath
                };

                fileDataList.Add(filePath, new List<Models.FileInfo> { fileInfo });
            }
        }

        /// <summary>
        /// Recursively searches the <c>folderPath</c> for files that match the <c>regex</c> and returns a dictionary of 
        /// file paths and file info.
        /// </summary>
        /// <param name="folderPath"></param>
        /// <param name="regex"></param>
        /// <param name="searchOption"></param>
        /// <returns></returns>
        public static Dictionary<string, List<Models.FileInfo>> DeduppedRootFolderFileSearch(string folderPath,
            string regex, SearchOption searchOption)
        {
            var files = Directory.GetFiles(folderPath, "*.*", searchOption);
            var filteredFiles = files.Where(f => Regex.IsMatch(f.ToLower(), regex, RegexOptions.None, TimeSpan.FromSeconds(1)));
            var deduppedFiles = new Dictionary<string, List<Models.FileInfo>>();
            
            foreach (var filePath in filteredFiles)
            {
                try
                {
                    Console.WriteLine(filePath);
                    var fileName = Path.GetFileName(filePath);
                    
                    // Check file size before attempting to hash
                    var fileInfo = new System.IO.FileInfo(filePath);
                    if (fileInfo.Length > MaxFileSizeForHashing)
                    {
                        Console.WriteLine($"Skipping file {filePath}: exceeds maximum size for hashing ({MaxFileSizeForHashing / (1024 * 1024)} MB)");
                        continue;
                    }
                    
                    var checksum = GetFileChecksum(filePath);
                    if (checksum == null)
                    {
                        Console.WriteLine($"Skipping file {filePath}: unable to compute checksum");
                        continue;
                    }
                    
                    var fileData = new Models.FileInfo
                    {
                        Name = fileName,
                        Hash = checksum,
                        Extension = Path.GetExtension(fileName),
                        Path = filePath
                    };

                    if (deduppedFiles.ContainsKey(checksum))
                    {
                        deduppedFiles[checksum].Add(fileData);
                    }
                    else
                    {
                        deduppedFiles.Add(checksum, new List<Models.FileInfo> { fileData });
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    Console.WriteLine($"Access denied to file {filePath}: {ex.Message}");
                }
                catch (IOException ex)
                {
                    Console.WriteLine($"I/O error accessing file {filePath}: {ex.Message}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error processing file {filePath}: {ex.Message}");
                }
            }
            
            return deduppedFiles;
        }

        /// <summary>
        /// Iterates through the list of <c>files</c> and removes all files that have the same checksum as an ealier file.
        /// </summary>
        /// <param name="files"></param>
        /// <returns>List of unique files</returns>
        public static List<Models.FileInfo> RemoveDuplicates(List<Models.FileInfo> files)
        {
            var deduppedFiles = new Dictionary<string, List<Models.FileInfo>>();
            
            foreach (var file in files)
            {
                try
                {
                    var fileName = Path.GetFileName(file.Path);

                    var checksum = GetFileChecksum(file.Path);
                    if (checksum == null)
                    {
                        continue;
                    }
                    
                    var fileInfo = new Models.FileInfo
                    {
                        Name = fileName,
                        Hash = checksum,
                        Extension = Path.GetExtension(fileName),
                        Path = file.Path
                    };

                    if (deduppedFiles.ContainsKey(checksum))
                    {
                        deduppedFiles[checksum].Add(fileInfo);
                    }
                    else
                    {
                        deduppedFiles.Add(checksum, new List<Models.FileInfo> { fileInfo });
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error processing file {file.Path}: {ex.Message}");
                }
            }
            
            var flattenedList = deduppedFiles.Select(x => x.Value.First()).ToList();
            return flattenedList;
        }

        /// <summary>
        /// Gets the SHA256 checksum of a file at <c>filePath</c>
        /// </summary>
        /// <param name="filePath"></param>
        /// <returns>The SHA256 checksum or null if an error occurs</returns>
        public static string? GetFileChecksum(string filePath)
        {
            try
            {
                using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                var checksum = CalculateChecksumFromStream(fileStream);
                return checksum;
            }
            catch (UnauthorizedAccessException ex)
            {
                Console.WriteLine($"Access denied to file {filePath}: {ex.Message}");
                return null;
            }
            catch (IOException ex)
            {
                Console.WriteLine($"I/O error reading file {filePath}: {ex.Message}");
                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error computing checksum for file {filePath}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Calculates the SHA256 checksum based off of the file stream
        /// </summary>
        /// <param name="stream"></param>
        /// <returns></returns>
        public static string CalculateChecksumFromStream(Stream stream)
        {
            using var bufferedStream = new BufferedStream(stream, 16 * 1024 * 1024);
            using var sha = SHA256.Create();
            byte[] checksum = sha.ComputeHash(bufferedStream);
            return BitConverter.ToString(checksum).Replace("-", String.Empty);
        }
    }
}
