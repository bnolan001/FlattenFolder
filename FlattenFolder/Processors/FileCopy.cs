namespace FlattenFolder.Processors
{
    public static class FileCopy
    {
        /// <summary>
        /// Copies the files from the <c>files</c> list to the <c>folderPath</c> folder.  
        /// If a duplicate file is found, the file is renamed with an index.
        /// </summary>
        /// <param name="files"></param>
        /// <param name="folderPath"></param>
        /// <param name="createFolderIfNotExists"></param>
        /// <returns></returns>
        public static List<Models.FileInfo> CopyFilesToFolder(List<Models.FileInfo> files,
            string folderPath, bool createFolderIfNotExists)
        {
            var filesNotCopied = new List<Models.FileInfo>();
            
            try
            {
                if (!Directory.Exists(folderPath))
                {
                    if (createFolderIfNotExists)
                    {
                        Directory.CreateDirectory(folderPath);
                    }
                    else
                    {
                        Console.WriteLine($"Destination folder does not exist: {folderPath}");
                        return files; // Return all files as not copied
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating destination folder {folderPath}: {ex.Message}");
                return files; // Return all files as not copied
            }

            foreach (Models.FileInfo file in files)
            {
                try
                {
                    if (string.IsNullOrEmpty(file?.Path) || string.IsNullOrEmpty(file?.Name))
                    {
                        Console.WriteLine("Skipping file with null or empty path/name");
                        filesNotCopied.Add(file);
                        continue;
                    }
                    
                    if (!File.Exists(file.Path))
                    {
                        Console.WriteLine($"Source file does not exist: {file.Path}");
                        filesNotCopied.Add(file);
                        continue;
                    }

                    var newFilePath = Path.Combine(folderPath, file.Name);
                    
                    // Try to copy with the original filename first
                    if (TryCopyFile(file.Path, newFilePath, overwrite: false))
                    {
                        continue; // Success, move to next file
                    }

                    // File exists, try with incremental naming
                    bool copied = false;
                    for (int index = 1; index < 10000; index++) // Reasonable limit instead of Int32.MaxValue
                    {
                        var fileName = string.IsNullOrEmpty(file.Extension) ? file.Name :
                            file.Name.Substring(0, file.Name.Length - file.Extension.Length);
                        fileName = $"{fileName}_{index}{file.Extension}";
                        newFilePath = Path.Combine(folderPath, fileName);
                        
                        if (TryCopyFile(file.Path, newFilePath, overwrite: false))
                        {
                            copied = true;
                            break;
                        }
                    }

                    if (!copied)
                    {
                        Console.WriteLine($"Unable to copy file {file.Path}: too many duplicates exist in destination");
                        filesNotCopied.Add(file);
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    Console.WriteLine($"Access denied copying file {file?.Path}: {ex.Message}");
                    filesNotCopied.Add(file);
                }
                catch (IOException ex)
                {
                    Console.WriteLine($"I/O error copying file {file?.Path}: {ex.Message}");
                    filesNotCopied.Add(file);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error copying file {file?.Path}: {ex.Message}");
                    filesNotCopied.Add(file);
                }
            }
            
            return filesNotCopied;
        }

        /// <summary>
        /// Attempts to copy a file, handling race conditions by catching exceptions
        /// </summary>
        /// <param name="sourcePath">Source file path</param>
        /// <param name="destPath">Destination file path</param>
        /// <param name="overwrite">Whether to overwrite if file exists</param>
        /// <returns>True if copy succeeded, false otherwise</returns>
        private static bool TryCopyFile(string sourcePath, string destPath, bool overwrite)
        {
            try
            {
                File.Copy(sourcePath, destPath, overwrite);
                return true;
            }
            catch (IOException) when (!overwrite)
            {
                // File already exists, which is expected when overwrite is false
                return false;
            }
            catch (IOException ex)
            {
                Console.WriteLine($"I/O error copying {sourcePath} to {destPath}: {ex.Message}");
                return false;
            }
            catch (UnauthorizedAccessException ex)
            {
                Console.WriteLine($"Access denied copying {sourcePath} to {destPath}: {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error copying {sourcePath} to {destPath}: {ex.Message}");
                return false;
            }
        }
    }
}
