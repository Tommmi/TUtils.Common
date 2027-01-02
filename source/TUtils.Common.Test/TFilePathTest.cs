using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static TUtils.Common.TFilePath.PathCompareResult;

namespace TUtils.Common.Test;

[TestClass]
public class TFilePathTest
{
	[TestMethod]
	[DataRow("report.project.final.txt", "report.project", "final", "txt")]
	[DataRow("archive.tar.gz", "archive", "tar", "gz")]
	[DataRow(".gitignore", ".gitignore", "", "")]
	[DataRow(".editor.config", ".editor", "config", "")]
	[DataRow("file..txt", "file.", "txt", "")]
	[DataRow("file.", "file.", "", "")]
	public void SplitFileNamePreservesEveryPart(string fileName, string baseName, string first, string second)
	{
		var path = new TFilePath(fileName);

		Assert.AreEqual(baseName, path.FileBaseName);
		Assert.AreEqual(first, path.FileExtension1);
		Assert.AreEqual(second, path.FileExtension2);
		Assert.AreEqual(fileName, path.FilePath);
	}

	[TestMethod]
	[DataRow(@"C:\")]
	[DataRow(@"C:File.txt")]
	[DataRow(@"D:")]
	[DataRow(@"\")]
	[DataRow(@"\\Server\Share")]
	[DataRow(@"\\Server\Share\")]
	[DataRow(@"relative\\Folder\")]
	[DataRow(@"C:/Case//Report.txt")]
	public void ParsingAndCopyingPreserveTheOriginalPath(string original)
	{
		var path = new TFilePath(original);

		Assert.AreEqual(original, path.FilePath);
		Assert.AreEqual(original, path.Copy().FilePath);
	}

	[TestMethod]
	public void CopyPreservesTheDirectoryAndEditedName()
	{
		string directory = Path.Combine("Work", "Reports");
		var path = new TFilePath(Path.Combine(directory, "Report.Month.Final.txt")) { FileSuffix = "-2" };

		TFilePath copy = path.Copy();
		copy.FileSuffix = "-3";

		Assert.AreEqual(directory, copy.ParentDirectory);
		Assert.AreEqual(Path.Combine(directory, "Report.Month-3.Final.txt"), copy.FilePath);
		Assert.AreEqual(Path.Combine(directory, "Report.Month-2.Final.txt"), path.FilePath);
	}

	[TestMethod]
	public void NormalizationKeepsTheRootAndDoesNotFoldCase()
	{
		string root = Path.GetPathRoot(Environment.CurrentDirectory);
		string absoluteFile = Path.Combine(root, "Old", "..", "Report.TXT");
		string absoluteFolder = Path.Combine(root, "MixedCase") + Path.DirectorySeparatorChar;

		Assert.AreEqual(root, TFilePath.NormalizeFolderPath(root));
		Assert.AreEqual(Path.Combine(root, "Report.TXT"), TFilePath.NormalizeFilePath(absoluteFile));
		Assert.AreEqual(Path.Combine(root, "MixedCase"), TFilePath.NormalizeFolderPath(absoluteFolder));
		Assert.AreEqual(Path.Combine(Environment.CurrentDirectory, "Relative.TXT"),
			TFilePath.NormalizeFilePath("Relative.TXT"));
	}

	[TestMethod]
	public void ComparePathsPreservesRootAndWildcardSemantics()
	{
		char separator = Path.DirectorySeparatorChar;
		string relativePath = Path.Combine("Work", "Report.txt");

		Assert.AreEqual(Else, TFilePath.ComparePaths(relativePath, separator + relativePath));
		Assert.AreEqual(Path1IsSubset, TFilePath.ComparePaths(relativePath, Path.Combine("Work", "*")));
		Assert.AreEqual(Path2IsSubset, TFilePath.ComparePaths(Path.Combine("Work", "*"), relativePath));
		if (OperatingSystem.IsWindows())
		{
			Assert.AreEqual(Else, TFilePath.ComparePaths(@"C:Work\Report.txt", @"C:\Work\Report.txt"));
			Assert.AreEqual(Equal, TFilePath.ComparePaths(@"C:\Work\Report.txt", @"c:\work\report.txt"));
			Assert.AreEqual(@"\\Server\Share", TFilePath.NormalizeFolderPath(@"\\Server\Share\"));
		}
	}

	[TestMethod]
	public void CopyFileRejectsEquivalentPathsWithoutChangingTheSource()
	{
		using var scratch = new ScratchDirectory();
		string source = scratch.GetPath("Source.txt");
		string sameFile = scratch.GetPath(".", "Source.txt");
		File.WriteAllText(source, "original");

		Assert.ThrowsExactly<IOException>(() => TFilePath.CopyFile(
			source, sameFile, overWrite: true, ignoreWriteProtection: true));

		Assert.AreEqual("original", File.ReadAllText(source));
	}

	[TestMethod]
	public void OverwritingAReadOnlyFileRequiresExplicitPermission()
	{
		using var scratch = new ScratchDirectory();
		string source = scratch.GetPath("Source.txt");
		var target = new FileInfo(scratch.GetPath("Target.txt"));
		File.WriteAllText(source, "new");
		File.WriteAllText(target.FullName, "old");
		target.IsReadOnly = true;
		try
		{
			Assert.ThrowsExactly<IOException>(() => TFilePath.CopyFile(
				source, target.FullName, overWrite: false, ignoreWriteProtection: true));
			Assert.ThrowsExactly<UnauthorizedAccessException>(() => TFilePath.CopyFile(
				source, target.FullName, overWrite: true, ignoreWriteProtection: false));
			Assert.IsTrue(File.GetAttributes(target.FullName).HasFlag(FileAttributes.ReadOnly));
			Assert.AreEqual("old", File.ReadAllText(target.FullName));

			TFilePath.CopyFile(source, target.FullName, overWrite: true, ignoreWriteProtection: true);

			Assert.AreEqual("new", File.ReadAllText(target.FullName));
		}
		finally
		{
			target.Refresh();
			if (target.Exists)
			{
				target.IsReadOnly = false;
			}
		}
	}

	[TestMethod]
	public void FailedOverwriteKeepsTheDestinationAndRemovesTheStagedFile()
	{
		if (!OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("This test relies on Windows file sharing.");
		}

		using var scratch = new ScratchDirectory();
		string source = scratch.GetPath("Source.txt");
		string target = scratch.GetPath("Target.txt");
		File.WriteAllText(source, "new");
		File.WriteAllText(target, "old");

		using (File.Open(source, FileMode.Open, FileAccess.Read, FileShare.None))
		{
			Assert.ThrowsExactly<IOException>(() => TFilePath.CopyFile(
				source, target, overWrite: true, ignoreWriteProtection: false));
		}

		Assert.AreEqual("old", File.ReadAllText(target));
		CollectionAssert.AreEquivalent(new[] { source, target }, Directory.GetFiles(scratch.GetPath()));
	}

	[TestMethod]
	public void CopyDirectoryRejectsTheSourceAndItsDescendantsBeforeWriting()
	{
		using var scratch = new ScratchDirectory();
		string source = Directory.CreateDirectory(scratch.GetPath("Source")).FullName;
		string nestedTarget = scratch.GetPath("Source", "Copy");
		string sourceFile = Path.Combine(source, "Original.txt");
		File.WriteAllText(sourceFile, "original");

		Assert.ThrowsExactly<IOException>(() => TFilePath.CopyDirectory(
			source, scratch.GetPath(".", "Source"), overWrite: true, ignoreWriteProtection: true));
		Assert.ThrowsExactly<IOException>(() => TFilePath.RecursiveCopyFiles(
			source, nestedTarget, fRecursive: true, overWrite: true,
			ignoreWriteProtection: true, ignoreMissingSource: false));

		Assert.IsFalse(Directory.Exists(nestedTarget));
		Assert.AreEqual("original", File.ReadAllText(sourceFile));
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void MissingSourceDoesNotCreateTheDestination(bool ignoreMissingSource)
	{
		using var scratch = new ScratchDirectory();
		string source = scratch.GetPath("Missing");
		string target = scratch.GetPath("Target");

		void CopyDirectory() => TFilePath.CopyDirectory(
			source, target, overWrite: false, ignoreWriteProtection: false, ignoreMissingSource);

		if (ignoreMissingSource)
		{
			CopyDirectory();
		}
		else
		{
			Assert.ThrowsExactly<DirectoryNotFoundException>(CopyDirectory);
		}

		Assert.IsFalse(Directory.Exists(target));
	}

	[TestMethod]
	public void DirectoryCopyValidatesNestedConflictsBeforeWriting()
	{
		using var scratch = new ScratchDirectory();
		string source = scratch.GetPath("Source");
		string target = scratch.GetPath("Target");
		Directory.CreateDirectory(scratch.GetPath("Source", "Nested"));
		Directory.CreateDirectory(target);
		File.WriteAllText(scratch.GetPath("Source", "Nested", "File.txt"), "new");
		File.WriteAllText(scratch.GetPath("Source", "Top.txt"), "top");
		File.WriteAllText(scratch.GetPath("Target", "Nested"), "keep");

		Assert.ThrowsExactly<IOException>(() => TFilePath.CopyDirectory(
			source, target, overWrite: true, ignoreWriteProtection: false));

		Assert.AreEqual("keep", File.ReadAllText(scratch.GetPath("Target", "Nested")));
		Assert.IsFalse(File.Exists(scratch.GetPath("Target", "Top.txt")));
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void DirectoryCopyHonorsRecursionAndAllowsADestinationWithTheSamePrefix(bool recursive)
	{
		using var scratch = new ScratchDirectory();
		string source = scratch.GetPath("Source");
		string target = scratch.GetPath("SourceCopy");
		Directory.CreateDirectory(scratch.GetPath("Source", "Nested"));
		File.WriteAllText(scratch.GetPath("Source", "Top.txt"), "top");
		File.WriteAllText(scratch.GetPath("Source", "Nested", "File.txt"), "nested");

		TFilePath.RecursiveCopyFiles(
			source, target, recursive, overWrite: false, ignoreWriteProtection: false, ignoreMissingSource: false);

		Assert.AreEqual("top", File.ReadAllText(scratch.GetPath("SourceCopy", "Top.txt")));
		string nestedFile = scratch.GetPath("SourceCopy", "Nested", "File.txt");
		if (recursive)
		{
			Assert.AreEqual("nested", File.ReadAllText(nestedFile));
		}
		else
		{
			Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(nestedFile)));
		}
	}

	private sealed class ScratchDirectory : IDisposable
	{
		private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("TFilePathTest-");

		public string GetPath(params string[] parts) => Path.Combine(_directory.FullName, Path.Combine(parts));

		public void Dispose() => _directory.Delete(recursive: true);
	}
}
