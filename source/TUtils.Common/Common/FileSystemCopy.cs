#nullable enable

using System;
using System.Collections.Generic;
using System.IO;

namespace TUtils.Common;

internal static class FileSystemCopy
{
	internal readonly record struct Policy(bool Overwrite, bool IgnoreWriteProtection, bool IgnoreMissingSource);

	private static readonly string _parentPathPrefix = ".." + Path.DirectorySeparatorChar;

	internal static void CopyFile(string sourcePath, string destinationPath, Policy policy)
	{
		var paths = new PathPair(GetFullCopyPath(sourcePath), GetFullCopyPath(destinationPath));
		if (!SourceExists(paths.Source, isDirectory: false, policy))
		{
			return;
		}

		ValidateParentDirectories(paths.Destination);
		string parent = Path.GetDirectoryName(paths.Destination)
			?? throw new IOException($"Expected a destination file path: '{paths.Destination}'.");
		if (!Directory.Exists(parent))
		{
			throw new DirectoryNotFoundException($"Destination directory not found: '{parent}'.");
		}

		PlanFileCopy(paths, policy).Execute();
	}

	internal static void CopyDirectory(
		string sourceDirectory,
		string destinationDirectory,
		bool includeSubdirectories,
		Policy policy)
	{
		var paths = new PathPair(
			Path.TrimEndingDirectorySeparator(GetFullCopyPath(sourceDirectory)),
			Path.TrimEndingDirectorySeparator(GetFullCopyPath(destinationDirectory)));
		if (!SourceExists(paths.Source, isDirectory: true, policy))
		{
			return;
		}

		ValidateParentDirectories(paths.Destination);
		DirectoryCopyPlan plan = PlanDirectoryCopy(paths, includeSubdirectories, policy);
		plan.Execute();
	}

	private static string GetFullCopyPath(string path)
	{
		string fullPath = Path.GetFullPath(path);
		bool isDevicePath = OperatingSystem.IsWindows()
			&& (fullPath.StartsWith(@"\\.\", StringComparison.Ordinal)
				|| fullPath.StartsWith(@"\\?\", StringComparison.Ordinal)
				|| fullPath.StartsWith(@"\??\", StringComparison.Ordinal));
		if (isDevicePath)
		{
			throw new NotSupportedException($"Copying Windows device paths is not supported: '{fullPath}'.");
		}

		return fullPath;
	}

	private static bool SourceExists(string source, bool isDirectory, Policy policy)
	{
		ValidateParentDirectories(source);
		if (GetExpectedAttributes(source, isDirectory).HasValue)
		{
			return true;
		}

		if (policy.IgnoreMissingSource)
		{
			return false;
		}

		if (isDirectory)
		{
			throw new DirectoryNotFoundException($"Source directory not found: '{source}'.");
		}

		throw new FileNotFoundException($"Source file not found: '{source}'.", source);
	}

	private static void ValidateParentDirectories(string path)
	{
		for (string? parent = Path.GetDirectoryName(path); parent is not null; parent = Path.GetDirectoryName(parent))
		{
			GetExpectedAttributes(parent, isDirectory: true);
		}
	}

	private static FileAttributes? GetExpectedAttributes(string path, bool isDirectory)
	{
		if (!isDirectory && Path.EndsInDirectorySeparator(path))
		{
			throw new IOException($"Expected a file path: '{path}'.");
		}

		FileAttributes attributes;
		try
		{
			attributes = File.GetAttributes(path);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return null;
		}

		RejectReparsePoint(path, attributes);
		bool isDirectoryOnDisk = attributes.HasFlag(FileAttributes.Directory);
		if (isDirectoryOnDisk != isDirectory)
		{
			string expectedType = isDirectory ? "directory" : "file";
			throw new IOException($"Expected a {expectedType}: '{path}'.");
		}

		return attributes;
	}

	private static void RejectReparsePoint(string path, FileAttributes attributes)
	{
		if (attributes.HasFlag(FileAttributes.ReparsePoint))
		{
			throw new IOException($"Copying through a symbolic link or reparse point is not supported: '{path}'.");
		}
	}

	private static FileCopyStep PlanFileCopy(PathPair paths, Policy policy)
	{
		bool isSamePath = Path.GetRelativePath(paths.Source, paths.Destination) == ".";
		if (isSamePath)
		{
			throw new IOException($"Cannot copy a file onto itself: '{paths.Source}'.");
		}

		FileAttributes? destinationAttributes = GetExpectedAttributes(paths.Destination, isDirectory: false);
		if (destinationAttributes.HasValue && !policy.Overwrite)
		{
			throw new IOException($"Destination file already exists: '{paths.Destination}'.");
		}

		bool isReadOnly = destinationAttributes?.HasFlag(FileAttributes.ReadOnly) == true;
		if (isReadOnly && !policy.IgnoreWriteProtection)
		{
			throw new UnauthorizedAccessException($"Destination file is read-only: '{paths.Destination}'.");
		}

		return new FileCopyStep(paths, destinationAttributes.HasValue, isReadOnly);
	}

	private static DirectoryCopyPlan PlanDirectoryCopy(PathPair root, bool includeSubdirectories, Policy policy)
	{
		var plan = new DirectoryCopyPlan();
		var pendingDirectories = new Queue<PathPair>();
		pendingDirectories.Enqueue(root);
		while (pendingDirectories.TryDequeue(out PathPair paths))
		{
			ValidateDirectoryDestination(root.Source, paths.Destination);
			plan.Directories.Add(paths.Destination);

			foreach (FileSystemInfo entry in new DirectoryInfo(paths.Source).EnumerateFileSystemInfos())
			{
				PlanEntry(entry, paths.Destination, includeSubdirectories, policy, pendingDirectories, plan);
			}
		}

		return plan;
	}

	private static void ValidateDirectoryDestination(string sourceRoot, string destination)
	{
		string relativePath = Path.GetRelativePath(sourceRoot, destination);
		bool isOutsideSource = Path.IsPathRooted(relativePath)
			|| relativePath == ".."
			|| relativePath.StartsWith(_parentPathPrefix, StringComparison.Ordinal);
		if (!isOutsideSource)
		{
			throw new IOException($"The destination must be outside the source directory: '{destination}'.");
		}

		GetExpectedAttributes(destination, isDirectory: true);
	}

	private static void PlanEntry(
		FileSystemInfo entry,
		string destinationDirectory,
		bool includeSubdirectories,
		Policy policy,
		Queue<PathPair> pendingDirectories,
		DirectoryCopyPlan plan)
	{
		FileAttributes attributes = entry.Attributes;
		bool isDirectory = attributes.HasFlag(FileAttributes.Directory);
		if (isDirectory && !includeSubdirectories)
		{
			return;
		}

		RejectReparsePoint(entry.FullName, attributes);
		var paths = new PathPair(entry.FullName, Path.Combine(destinationDirectory, entry.Name));
		if (isDirectory)
		{
			pendingDirectories.Enqueue(paths);
			return;
		}

		plan.Files.Add(PlanFileCopy(paths, policy));
	}

	private readonly record struct PathPair(string Source, string Destination);

	private sealed class DirectoryCopyPlan
	{
		public List<string> Directories { get; } = [];
		public List<FileCopyStep> Files { get; } = [];

		public void Execute()
		{
			foreach (string directory in Directories)
			{
				Directory.CreateDirectory(directory);
			}

			foreach (FileCopyStep file in Files)
			{
				file.Execute();
			}
		}
	}

	private readonly record struct FileCopyStep(PathPair Paths, bool ReplaceExisting, bool ClearReadOnly)
	{
		public void Execute()
		{
			if (!ReplaceExisting)
			{
				File.Copy(Paths.Source, Paths.Destination, overwrite: false);
				return;
			}

			string stagedPath = ReserveStagedPath();
			try
			{
				File.Copy(Paths.Source, stagedPath, overwrite: true);
				InstallReplacement(stagedPath);
			}
			catch
			{
				DeleteStagedFile(stagedPath);
				throw;
			}
		}

		private string ReserveStagedPath()
		{
			string directory = Path.GetDirectoryName(Paths.Destination)!;
			string stagedPath = Path.Combine(directory, Path.GetRandomFileName());
			using var stagedFile = File.Open(stagedPath, FileMode.CreateNew, FileAccess.Write);
			return stagedPath;
		}

		private void InstallReplacement(string stagedPath)
		{
			if (!ClearReadOnly)
			{
				File.Move(stagedPath, Paths.Destination, overwrite: true);
				return;
			}

			FileAttributes attributes = File.GetAttributes(Paths.Destination);
			File.SetAttributes(Paths.Destination, attributes & ~FileAttributes.ReadOnly);
			try
			{
				File.Move(stagedPath, Paths.Destination, overwrite: true);
			}
			catch (Exception copyException)
			{
				RestoreAttributes(attributes, copyException);
				throw;
			}
		}

		private void RestoreAttributes(FileAttributes attributes, Exception copyException)
		{
			try
			{
				File.SetAttributes(Paths.Destination, attributes);
			}
			catch (Exception restoreException) when (restoreException is IOException or UnauthorizedAccessException)
			{
				throw new IOException(
					$"Could not restore the file attributes after copying failed: '{Paths.Destination}'.",
					new AggregateException(copyException, restoreException));
			}
		}

		private static void DeleteStagedFile(string stagedPath)
		{
			var stagedFile = new FileInfo(stagedPath);
			if (!stagedFile.Exists)
			{
				return;
			}

			if (stagedFile.IsReadOnly)
			{
				stagedFile.IsReadOnly = false;
			}

			stagedFile.Delete();
		}
	}
}
