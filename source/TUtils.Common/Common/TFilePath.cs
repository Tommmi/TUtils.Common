using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TUtils.Common.Extensions;
using TUtils.Common.Logging;

// ReSharper disable UnusedMember.Global
// ReSharper disable MemberCanBePrivate.Global

namespace TUtils.Common
{ 
	/// <summary>
	/// Represents a file path.
	/// Splits a file path into 
	/// <![CDATA[
	/// <ParentDirectory>\<FileBaseName>[<FileSuffix>][.FileExtension1][.FileExtension2]
	/// ]]>
	/// Provides some static helper methods for file and folder manipulation
	/// </summary>
	// ReSharper disable once InconsistentNaming
	public class TFilePath
	{
		private static readonly char[] _directorySeparators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];
		private readonly string _pathPrefix = string.Empty;

		#region private

		#region private static

		private static T CatchAllExceptions<T>(bool throwException, Func<T> func, T resultOnException)
		{
			if (throwException)
			{
				return func();
			}
			else
			{
				try
				{
					return func();
				}
				catch
				{
					return resultOnException;
				}
			}
		}

		private static bool CatchAllException(bool throwException, Func<bool> func)
		{
			return CatchAllExceptions(throwException, func, false);
		}

		private static void DeleteDirectoryInternal(string dirPath)
		{
			MakeWritable(false, dirPath);
			Do4EachFileAndDirectory(dirPath, MakeWritable, false);
			Directory.Delete(dirPath, true);
		}

		#endregion

		#endregion

		#region public

		// ReSharper disable once ClassNeverInstantiated.Global
		public class Context
		{
			public ITLog Logger { get; }

			public Context(
				ITLog logger)
			{
				Logger = logger;
			}
		}

		#region public static

		/// <summary>
		/// ensures that given path ends with "\"
		/// </summary>
		/// <param name="dirPath"></param>
		/// <returns></returns>
		public static string AppendSeperator(string dirPath)
		{
			if (!dirPath.EndsWith(Path.DirectorySeparatorChar.ToString()))
			{
				dirPath += Path.DirectorySeparatorChar;
			}
			return dirPath;
		}

		/// <summary>
		/// Copies a file and optionally replaces the destination, even when it is read-only.
		/// </summary>
		/// <param name="sourcePath">The source file path.</param>
		/// <param name="destPath">The destination file path.</param>
		/// <param name="overWrite">Whether to replace an existing destination.</param>
		/// <param name="ignoreWriteProtection">
		/// Whether to clear the destination's read-only flag when overwriting.
		/// </param>
		public static void CopyFile(string sourcePath, string destPath, bool overWrite, bool ignoreWriteProtection)
		{
			// ReSharper disable once IntroduceOptionalParameters.Global
			CopyFile(sourcePath, destPath, overWrite, ignoreWriteProtection, ignoreMissingSource: false);
		}

		/// <summary>
		/// Copies a file and optionally replaces the destination, even when it is read-only.
		/// </summary>
		/// <remarks>
		/// Source and destination are validated before copying. Paths through reparse points are rejected.
		/// An existing destination is replaced only after the new copy is complete.
		/// </remarks>
		/// <param name="sourcePath">The source file path.</param>
		/// <param name="destPath">The destination file path.</param>
		/// <param name="overWrite">Whether to replace an existing destination.</param>
		/// <param name="ignoreWriteProtection">
		/// Whether to clear the destination's read-only flag when overwriting.
		/// </param>
		/// <param name="ignoreMissingSource">Whether to skip copying when the source file does not exist.</param>
		// ReSharper disable once MemberCanBePrivate.Global
		public static void CopyFile(
			string sourcePath,
			string destPath,
			bool overWrite,
			bool ignoreWriteProtection,
			bool ignoreMissingSource)
		{
			var policy = new FileSystemCopy.Policy(
				Overwrite: overWrite,
				IgnoreWriteProtection: ignoreWriteProtection,
				IgnoreMissingSource: ignoreMissingSource);
			FileSystemCopy.CopyFile(sourcePath, destPath, policy);
		}

		/// <summary>
		/// Copies the content of the folder sourceDir to the folder destDir.
		/// Creates the destination folder if the source exists and validation succeeds.
		/// </summary>
		/// <param name="sourceDir">path to source folder (with or without terminationg "\"</param>
		/// <param name="destDir">
		/// This directory will be created, if it doesn't exist
		/// </param>
		/// <param name="overWrite"></param>
		/// <param name="ignoreWriteProtection"></param>
		public static void CopyDirectory(string sourceDir, string destDir, bool overWrite, bool ignoreWriteProtection)
		{
			// ReSharper disable once IntroduceOptionalParameters.Global
			CopyDirectory(sourceDir, destDir, overWrite, ignoreWriteProtection, ignoreMissingSource: false);
		}

		/// <summary>
		/// Copies the content of the folder sourceDir to the folder destDir.
		/// Creates the destination folder if the source exists and validation succeeds.
		/// </summary>
		/// <remarks>
		/// The destination must not be the source or a directory inside it.
		/// Existing path conflicts and reparse points are rejected before copying.
		/// Copying is not transactional; later I/O errors can still leave a partial copy.
		/// </remarks>
		/// <param name="sourceDir">path to source folder (with or without terminationg "\"</param>
		/// <param name="destDir">
		/// This directory will be created, if it doesn't exist
		/// </param>
		/// <param name="overWrite"></param>
		/// <param name="ignoreWriteProtection"></param>
		/// <param name="ignoreMissingSource"></param>
		public static void CopyDirectory(
			string sourceDir,
			string destDir,
			bool overWrite,
			bool ignoreWriteProtection,
			bool ignoreMissingSource)
		{
			RecursiveCopyFiles(sourceDir, destDir, fRecursive: true, overWrite, ignoreWriteProtection, ignoreMissingSource);
		}

		public static string Combine(string path1, string path2)
		{
			return path1.Combine(path2);
		}

		/// <summary>
		/// Compares path patterns lexically, without resolving them against the current directory.
		/// </summary>
		/// <remarks>
		/// Roots must match. A wildcard matches one segment; Windows comparisons ignore case.
		///
		/// \section1\section2.extension (allowed)
		/// \section1\section2 (allowed)
		/// \section1\*.extension (not allowed)
		/// \section1\* (allowed)
		/// \*\section1\section2\ (allowed)
		/// *\section1\section2\ (allowed)
		/// </remarks>
		/// <param name="path1"></param>
		/// <param name="path2"></param>
		/// <returns></returns>
		public static PathCompareResult ComparePaths(string path1, string path2)
		{
			ArgumentNullException.ThrowIfNull(path1);
			ArgumentNullException.ThrowIfNull(path2);

			StringComparison comparison = OperatingSystem.IsWindows()
				? StringComparison.OrdinalIgnoreCase
				: StringComparison.Ordinal;
			string firstRoot = Path.GetPathRoot(path1) ?? string.Empty;
			string secondRoot = Path.GetPathRoot(path2) ?? string.Empty;
			if (!string.Equals(firstRoot, secondRoot, comparison))
			{
				return PathCompareResult.Else;
			}

			return ComparePathSegments(GetPathSegments(path1), GetPathSegments(path2), comparison);
		}

		private static string[] GetPathSegments(string path)
		{
			int rootLength = Path.GetPathRoot(path.AsSpan()).Length;
			return path[rootLength..].Split(_directorySeparators, StringSplitOptions.RemoveEmptyEntries);
		}

		private static PathCompareResult ComparePathSegments(
			string[] firstSegments,
			string[] secondSegments,
			StringComparison comparison)
		{
			bool firstIsMoreSpecific = firstSegments.Length > secondSegments.Length;
			bool secondIsMoreSpecific = secondSegments.Length > firstSegments.Length;
			int sharedDepth = Math.Min(firstSegments.Length, secondSegments.Length);
			for (int i = 0; i < sharedDepth; i++)
			{
				string firstSegment = firstSegments[i];
				string secondSegment = secondSegments[i];
				if (string.Equals(firstSegment, secondSegment, comparison))
				{
					continue;
				}

				if (firstSegment == "*")
				{
					secondIsMoreSpecific = true;
					continue;
				}

				if (secondSegment == "*")
				{
					firstIsMoreSpecific = true;
					continue;
				}

				return PathCompareResult.Else;
			}

			return (firstIsMoreSpecific, secondIsMoreSpecific) switch
			{
				(true, false) => PathCompareResult.Path1IsSubset,
				(false, true) => PathCompareResult.Path2IsSubset,
				(false, false) => PathCompareResult.Equal,
				_ => PathCompareResult.Else
			};
		}

		/// <summary>
		/// Deletes given file
		/// Removes write protection from file, if neccessary.
		/// </summary>
		public static void DeleteFile(string filePath)
		{
			try
			{
				File.Delete(filePath);
			}
			catch(UnauthorizedAccessException)
			{
				MakeWritable(true, filePath);
				File.Delete(filePath);
			}
		}

		public static bool TryDeleteFile(string filePath)
		{
			try
			{
				DeleteFile(filePath);
				return true;
			}
			catch
			{
				return false;
			}
		}

		/// <summary>
		/// Visits the files and subdirectories of the given directory.
		/// </summary>
		/// <param name="dirPath">path to parent folder</param>
		/// <param name="handler"></param>
		/// <param name="topLevelFilesFirst">Whether to visit parent directories before their contents.</param>
		/// <returns>false, if iteration was canceled when handler method returned false</returns>
		public static bool Do4EachFileAndDirectory(
			string dirPath,
			OnFileOrDirectoryMethod handler,
			bool topLevelFilesFirst)
		{
			if (topLevelFilesFirst)
			{
				return VisitFiles(dirPath, handler)
					&& VisitSubdirectories(dirPath, handler, topLevelFilesFirst);
			}

			return VisitSubdirectories(dirPath, handler, topLevelFilesFirst)
				&& VisitFiles(dirPath, handler);
		}

		private static bool VisitFiles(string directoryPath, OnFileOrDirectoryMethod visitFunc)
		{
			return Directory.GetFiles(directoryPath).All(path => visitFunc(isFile: true, path));
		}

		private static bool VisitSubdirectories(
			string directoryPath,
			OnFileOrDirectoryMethod visitFunc,
			bool visitParentsFirst)
		{
			foreach (string subdirectoryPath in Directory.GetDirectories(directoryPath))
			{
				if (!VisitSubdirectory(subdirectoryPath, visitFunc, visitParentsFirst))
				{
					return false;
				}
			}

			return true;
		}

		private static bool VisitSubdirectory(
			string directoryPath,
			OnFileOrDirectoryMethod visitFunc,
			bool visitParentsFirst)
		{
			if (visitParentsFirst)
			{
				return visitFunc(isFile: false, AppendSeperator(directoryPath))
					&& Do4EachFileAndDirectory(directoryPath, visitFunc, topLevelFilesFirst: true);
			}

			return Do4EachFileAndDirectory(directoryPath, visitFunc, topLevelFilesFirst: false)
				&& visitFunc(isFile: false, AppendSeperator(directoryPath));
		}

		/// <summary>
		/// Deletes given folder recursively.
		/// Removes write protection from files, if neccessary.
		/// </summary>
		/// <param name="dirPath"></param>
		public static void DeleteDirectory(string dirPath)
		{
			try
			{
				Directory.Delete(dirPath, true);
			}
			catch (UnauthorizedAccessException)
			{
				DeleteDirectoryInternal(dirPath);
			}
			catch (IOException)
			{
				DeleteDirectoryInternal(dirPath);
			}
		}

		/// <summary>
		/// ensures that given folder path exists
		/// </summary>
		/// <param name="folderPath"></param>
		/// <param name="throwException">false, if all exceptions should be catched</param>
		/// <returns>true, if succeeded</returns>
		public static bool EnsureFolder(string folderPath, bool throwException)
		{
			return CatchAllException(throwException, () =>
				                                         {
					                                         Directory.CreateDirectory(folderPath);
					                                         return true;
				                                         });
		}

		public static void EmptyFolder(string folderPath)
		{
			Do4EachFileAndDirectory(
				folderPath,
				(isFile, path) =>
					{
						MakeWritable(isFile, path);
					
						if (isFile)
							DeleteFile(path);
						else
							DeleteDirectory(path);

						return true;
					},
				false);

		}

		/// <summary>
		/// looks for a given file path (e.g. "\a\b\c\zzz.rrr")
		/// a file which doesn't exist yet ("\a\b\c\zzz1.rrr" or "\a\b\c\zzz2.rrr", ...).
		/// </summary>
		/// <param name="filePath"></param>
		/// <returns></returns>
		public static string FindFreeFileName(string filePath)
		{
			TFilePath tFilePath = new TFilePath(filePath);
			int suffix = 1;
			while (File.Exists(tFilePath.FilePath))
			{
				tFilePath.FileSuffix = suffix.ToString();
				suffix++;
			}
			return tFilePath.FilePath;
		}

		/// <summary>
		/// returns all subfiles, which meet given condition
		/// </summary>
		/// <param name="folderPath"></param>
		/// <param name="condition">
		/// bool condition(string filePath)
		/// </param>
		/// <returns></returns>
		public static IEnumerable<string> FindFilesInFolder(string folderPath, Func<string,bool> condition)
		{
			if ( !Directory.Exists(folderPath))
				yield break;
			foreach (var filepath in Directory.GetFiles(folderPath).ToList())
				if (condition(filepath))
					yield return filepath;
		}

		/// <summary>
		/// looks for a given folder path (e.g. "\a\b\c\zzz")
		/// a folder name which doesn't exist yet ("\a\b\c\zzz1" or "\a\b\c\zzz2", ...).
		/// </summary>
		/// <param name="folderPath"></param>
		/// <returns></returns>
		public static string FindFreeFolderName(string folderPath)
		{
			TFilePath tFilePath = new TFilePath(folderPath);
			int suffix = new Random().Next(1000);
			while (Directory.Exists(tFilePath.FilePath))
			{
				tFilePath.FileSuffix = suffix.ToString();
				suffix++;
			}
			return tFilePath.FilePath;
		}


		/// <summary>
		/// Resolves a file path to a full path without forcing its spelling to lowercase.
		/// </summary>
		/// <remarks>Uses the current directory for relative paths and does not resolve symbolic links.</remarks>
		/// <param name="filePath">The path to normalize.</param>
		public static string NormalizeFilePath(string filePath)
		{
			return Path.GetFullPath(filePath);
		}

		/// <summary>
		/// Resolves a directory path to a full path and trims the trailing separator, except at the root.
		/// </summary>
		/// <param name="folderPath">The path to normalize.</param>
		public static string NormalizeFolderPath(string folderPath)
		{
			return Path.TrimEndingDirectorySeparator(NormalizeFilePath(folderPath));
		}

		/// <summary>
		/// makes given folder or file writable.
		/// </summary>
		/// <param name="isFile"></param>
		/// <param name="path"></param>
		/// <returns></returns>
		public static bool MakeWritable(bool isFile, string path)
		{
			if (isFile)
			{
				if (File.Exists(path))
				{
					// ReSharper disable once UseObjectOrCollectionInitializer
					var fileInfo = new FileInfo(path);
					fileInfo.Attributes = FileAttributes.Normal;
				}
			}
			else
			{
				if (Directory.Exists(path))
				{
					// ReSharper disable once UseObjectOrCollectionInitializer
					var info = new DirectoryInfo(path);
					info.Attributes = FileAttributes.Normal;
				}
			}
			return true;
		}

		/// <summary>
		/// Copies the contents of sourceDir to destDir, optionally including subdirectories.
		/// Creates the destination folder if the source exists and validation succeeds.
		/// </summary>
		/// <param name="sourceDir"></param>
		/// <param name="destDir"></param>
		/// <param name="fRecursive"></param>
		/// <param name="overWrite"></param>
		/// <param name="ignoreWriteProtection"></param>
		/// <param name="ignoreMissingSource"></param>
		// ReSharper disable once MemberCanBePrivate.Global
		public static void RecursiveCopyFiles(
			string sourceDir,
			string destDir,
			bool fRecursive,
			bool overWrite,
			bool ignoreWriteProtection,
			bool ignoreMissingSource)
		{
			var policy = new FileSystemCopy.Policy(
				Overwrite: overWrite,
				IgnoreWriteProtection: ignoreWriteProtection,
				IgnoreMissingSource: ignoreMissingSource);
			FileSystemCopy.CopyDirectory(sourceDir, destDir, includeSubdirectories: fRecursive, policy);
		}

		public static bool TryReadAllText(Context context, string filePath, Encoding encoding, out string content)
		{
			try
			{
				using (var streamReader = new StreamReader(filePath, encoding))
				{
					content = streamReader.ReadToEnd();
				}

				return true;
			}
			catch (Exception e)
			{
				context.Logger.LogException(e);
			}

			content = null;
			return false;
		}

		public static bool WriteFile(Context context, string filePath, string fileContent, bool throwException)
		{
			try
			{
				if (filePath.IsNullOrEmpty())
					return false;
				var folderPath = Path.GetDirectoryName(filePath);
				if (!EnsureFolder(folderPath, throwException))
					return false;
				if (File.Exists(filePath))
					MakeWritable(true, filePath);

				using(var file = File.CreateText(filePath!))
				{
					file.Write(fileContent);
				}
				return true;
			}
			catch (Exception e)
			{
				context.Logger.LogException(e);
				if ( throwException)
					throw new ApplicationException("6q3dhcwe",e);
				return false;
			}
		}

		#endregion

		public enum PathCompareResult
		{
			Equal,
			Path1IsSubset,
			Path2IsSubset,
			Else
		}

		public TFilePath()
		{
			FileSuffix = String.Empty;
			ParentDirectory = String.Empty;
			FileBaseName = String.Empty;
			FileExtension1 = String.Empty;
			FileExtension2 = String.Empty;
		}

		/// <summary>
		/// Splits the path without changing its spelling or making it absolute.
		/// </summary>
		/// <remarks>
		/// Up to two nonempty extensions are recognized. Leading dots belong to the base name.
		/// </remarks>
		/// <param name="filePath">The path to split.</param>
		public TFilePath(string filePath) : this()
		{
			ArgumentNullException.ThrowIfNull(filePath);
			ReadOnlySpan<char> fileName = Path.GetFileName(filePath.AsSpan());
			_pathPrefix = filePath[..^fileName.Length];
			ParentDirectory = Path.GetDirectoryName(filePath) ?? string.Empty;
			SplitFileName(fileName);
		}

		private TFilePath(TFilePath original)
		{
			_pathPrefix = original._pathPrefix;
			ParentDirectory = original.ParentDirectory;
			FileBaseName = original.FileBaseName;
			FileSuffix = original.FileSuffix;
			FileExtension1 = original.FileExtension1;
			FileExtension2 = original.FileExtension2;
		}

		private void SplitFileName(ReadOnlySpan<char> fileName)
		{
			int leadingDots = fileName.Length - fileName.TrimStart('.').Length;
			int lastDot = fileName.LastIndexOf('.');
			bool hasExtension = lastDot > leadingDots && lastDot < fileName.Length - 1;
			if (!hasExtension)
			{
				FileBaseName = fileName.ToString();
				return;
			}

			int previousDot = fileName[..lastDot].LastIndexOf('.');
			bool hasTwoExtensions = previousDot > leadingDots && previousDot < lastDot - 1;
			if (hasTwoExtensions)
			{
				FileBaseName = fileName[..previousDot].ToString();
				FileExtension1 = fileName[(previousDot + 1)..lastDot].ToString();
				FileExtension2 = fileName[(lastDot + 1)..].ToString();
				return;
			}

			FileBaseName = fileName[..lastDot].ToString();
			FileExtension1 = fileName[(lastDot + 1)..].ToString();
		}

		/// <summary>
		/// <![CDATA[
		/// <ParentDirectory>\<FileBaseName>[<FileSuffix>][.FileExtension1][.FileExtension2]
		/// ]]>
		/// </summary>
		public string FileBaseName { get; set; }
		/// <summary>
		/// <![CDATA[
		/// <ParentDirectory>\<FileBaseName>[<FileSuffix>][.FileExtension1][.FileExtension2]
		/// ]]>
		/// </summary>
		public string FileSuffix { get; set; }
		/// <summary>
		/// <![CDATA[
		/// <ParentDirectory>\<FileBaseName>[<FileSuffix>][.FileExtension1][.FileExtension2]
		/// ]]>
		/// </summary>
		public string FileExtension1 { get; set; }
		/// <summary>
		/// <![CDATA[
		/// <ParentDirectory>\<FileBaseName>[<FileSuffix>][.FileExtension1][.FileExtension2]
		/// ]]>
		/// </summary>
		public string FileExtension2 { get; set; }

		/// <summary>
		/// Combines the original path prefix with the current file name, preserving the original separators.
		/// </summary>
		public string FilePath => _pathPrefix + FileName;

		/// <summary>
		/// <![CDATA[
		/// <FileBaseName>[<FileSuffix>][.FileExtension1][.FileExtension2]
		/// ]]>
		/// </summary>
		public string FileName
		{
			get
			{
				string fileName = FileBaseName + FileSuffix;
				if (!string.IsNullOrEmpty(FileExtension1))
					fileName = fileName + "." + FileExtension1;
				if (!string.IsNullOrEmpty(FileExtension2))
					fileName = fileName + "." + FileExtension2;

				return fileName;
			}
		}

		/// <summary>
		/// <![CDATA[
		/// <ParentDirectory>\<FileBaseName>[<FileSuffix>][.FileExtension1][.FileExtension2]
		/// ]]>
		/// </summary>
		public string ParentDirectory { get; }

		/// <summary>
		/// Clones this instance
		/// </summary>
		/// <returns></returns>
		public TFilePath Copy() => new(this);

		/// <summary>
		/// 
		/// </summary>
		/// <param name="isFile"></param>
		/// <param name="path"></param>
		/// <returns>false, if iteration must be canceled</returns>
		public delegate bool OnFileOrDirectoryMethod(bool isFile, string path);


		/// <summary>
		/// <![CDATA[
		/// <ParentDirectory>\<FileBaseName>[<FileSuffix>][.FileExtension1][.FileExtension2]
		/// ]]>
		/// </summary>
		public override string ToString()
		{
			return FilePath;
		}

		#endregion
	}
}
