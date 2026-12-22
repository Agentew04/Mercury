using System.Text.Json;
using System.Xml.Serialization;
using Mercury.Editor.Extensions;

namespace Mercury.Engine.Test.Common;

[TestClass]
public class PathTest {

    [TestMethod]
    public void TestRelativeDirectoryParts() {
        string path = "bin/test/folder";
        PathObject obj = path.ToDirectoryPath();
        
        Assert.IsFalse(obj.IsAbsolute);
        Assert.IsTrue(obj.IsDirectory);
        Assert.IsFalse(obj.IsFile);
        CollectionAssert.AreEqual(new[]{"bin", "test", "folder"}, obj.Parts);
    }

    [TestMethod]
    public void TestAbsoluteDirectoryPartsWindows() {
        string path = "C:\\Test\\Folder";
        PathObject obj = path.ToDirectoryPath();
        
        Assert.IsTrue(obj.IsAbsolute);
        Assert.IsFalse(obj.IsFile);
        Assert.IsTrue(obj.IsDirectory);
        CollectionAssert.AreEqual(new[]{"C:", "Test", "Folder"}, obj.Parts);
    }
    
    [TestMethod]
    public void TestAbsoluteDirectoryPartsLinux() {
        string path = "/Test/Folder/obj";
        PathObject obj = path.ToDirectoryPath();
        
        Assert.IsTrue(obj.IsAbsolute);
        Assert.IsFalse(obj.IsFile);
        Assert.IsTrue(obj.IsDirectory);
        CollectionAssert.AreEqual(new[]{"Test", "Folder", "obj"}, obj.Parts);
    }
    
    [TestMethod]
    public void TestDirectoryPartsMixed() {
        string path = "/Test/Folder\\dir";
        PathObject obj = path.ToDirectoryPath();
        
        Assert.IsTrue(obj.IsAbsolute);
        Assert.IsFalse(obj.IsFile);
        Assert.IsTrue(obj.IsDirectory);
        CollectionAssert.AreEqual(new[]{"Test", "Folder", "dir"}, obj.Parts);
    }

    [TestMethod]
    public void TestDirectoryTrailingSlash() {
        string path = "folder1/folder2/";
        PathObject obj = path.ToDirectoryPath();
        
        Assert.IsFalse(obj.IsAbsolute);
        Assert.IsFalse(obj.IsFile);
        Assert.IsTrue(obj.IsDirectory);
        CollectionAssert.AreEqual(new[]{"folder1", "folder2"}, obj.Parts);
    }

    [TestMethod]
    public void TestFileWithExtension() {
        string path = "folder1/file.txt";
        PathObject obj = path.ToFilePath();
        
        Assert.IsFalse(obj.IsAbsolute);
        Assert.IsTrue(obj.IsFile);
        Assert.IsFalse(obj.IsDirectory);
        CollectionAssert.AreEqual(new[]{"folder1"}, obj.Parts);
        Assert.AreEqual("file", obj.Filename);
        Assert.AreEqual(".txt", obj.Extension);
        Assert.AreEqual("file.txt", obj.FullFileName);
    }
    
    [TestMethod]
    public void TestFileWithExtensionTrailing() {
        string path = "folder1/file.txt/";
        Assert.Throws<NotSupportedException>(() => {
            _ = path.ToFilePath();
        });
    }

    [TestMethod]
    public void TestFileWithoutExtension() {
        string path = "folder1/folder2/file";
        PathObject obj = path.ToFilePath();
        
        Assert.IsFalse(obj.IsAbsolute);
        Assert.IsTrue(obj.IsFile);
        Assert.IsFalse(obj.IsDirectory);
        CollectionAssert.AreEqual(new[]{"folder1", "folder2"}, obj.Parts);
        Assert.AreEqual(string.Empty, obj.Extension);
        Assert.AreEqual("file", obj.Filename);
        Assert.AreEqual("file", obj.FullFileName);
    }
    
    [TestMethod]
    public void TestFileWithoutExtensionTrailing() {
        string path = "folder1/file/";
        Assert.Throws<NotSupportedException>(() => {
            _ = path.ToFilePath();
        });
    }
    
    [DataRow("folder1/folder2", true)]
    [DataRow("folder1/folder2/", true)]
    [DataRow("/folder1/folder2", false)]
    [DataRow("/folder1/folder2/", false)]
    [TestMethod]
    public void TestDirectoryAppendLinux(string path, bool relative) {
        PathObject obj1 = path.ToDirectoryPath();

        PathObject obj2 = obj1.Folders("folder3", "folder4");
        
        Assert.AreEqual(relative, !obj2.IsAbsolute);
        Assert.IsFalse(obj2.IsFile);
        Assert.IsTrue(obj2.IsDirectory);
        CollectionAssert.AreEqual(new[]{"folder1", "folder2", "folder3", "folder4"}, obj2.Parts);
    }
    
    [DataRow("C:\\folder1/folder2", false)]
    [DataRow("C:\\folder1/folder2/", false)]
    [DataRow("C:/folder1/folder2", false)]
    [DataRow("C:/folder1/folder2/", false)]
    [TestMethod]
    public void TestDirectoryAppendWindows(string path, bool relative) {
        PathObject obj1 = path.ToDirectoryPath();

        PathObject obj2 = obj1.Folders("folder3", "folder4");
        
        Assert.AreEqual(relative, !obj2.IsAbsolute);
        Assert.IsFalse(obj2.IsFile);
        Assert.IsTrue(obj2.IsDirectory);
        CollectionAssert.AreEqual(new[]{"C:", "folder1", "folder2", "folder3", "folder4"}, obj2.Parts);
    }

    [TestMethod]
    public void TestFileFromDirectory() {
        string path = "/folder1/folder2";
        PathObject objDir = path.ToDirectoryPath();
        PathObject objFile = objDir.File("file.txt");
        
        Assert.IsTrue(objFile.IsFile);
        Assert.IsFalse(objFile.IsDirectory);
        Assert.IsTrue(objFile.IsAbsolute);
        Assert.AreEqual("file", objFile.Filename);
        Assert.AreEqual(".txt", objFile.Extension);
        Assert.AreEqual("file.txt", objFile.FullFileName);
    }

    [TestMethod]
    public void TestFileFromFileThrows() {
        string path = "folder1/folder2/file.txt";
        PathObject obj1 = path.ToFilePath();
        Assert.Throws<NotSupportedException>(() => {
            _ = obj1.File("file2.txt");
        });
    }
    
    [TestMethod]
    public void TestDirectoryFromFileThrows() {
        string path = "folder1/folder2/file.txt";
        PathObject obj1 = path.ToFilePath();
        Assert.Throws<NotSupportedException>(() => {
            _ = obj1.Folder("folder3");
        });
    }

    [TestMethod]
    public void TestDirectoryToString() {
        string path = "folder1/folder2";
        PathObject obj = path.ToDirectoryPath();
        Assert.AreEqual($"folder1{Path.DirectorySeparatorChar}folder2{Path.DirectorySeparatorChar}", obj.ToString());
    }
    
    [TestMethod]
    public void TestFileToString() {
        string path = "folder1/folder2/file.txt";
        PathObject obj = path.ToFilePath();
        Assert.AreEqual($"folder1{Path.DirectorySeparatorChar}folder2{Path.DirectorySeparatorChar}file.txt", obj.ToString());
    }

    [TestMethod]
    public void TestDirectorySerialization() {
        using MemoryStream ms = new();
        XmlSerializer serializer = new(typeof(PathObject));
        string path = "folder1/folder2/";
        PathObject obj1 = path.ToDirectoryPath();
        serializer.Serialize(ms, obj1);

        ms.Seek(0, SeekOrigin.Begin);
        using StreamReader reader = new(ms, leaveOpen: true);
        Console.WriteLine(reader.ReadToEnd());
        ms.Seek(0, SeekOrigin.Begin);
        PathObject? obj2N = (PathObject?)serializer.Deserialize(ms);
        if (obj2N is null) {
            Assert.Fail();
            return;
        }
        PathObject obj2 = obj2N.Value;
        
        Assert.AreEqual(obj1.IsDirectory, obj2.IsDirectory);
        Assert.AreEqual(obj1.IsFile, obj2.IsFile);
        Assert.AreEqual(obj1.IsAbsolute, obj2.IsAbsolute);
        Assert.AreEqual(obj1.Filename, obj2.Filename);
        Assert.AreEqual(obj1.Extension, obj2.Extension);
        CollectionAssert.AreEqual(obj1.Parts.ToArray(), obj2.Parts.ToArray());
    }
    
    [TestMethod]
    public void TestFileSerialization() {
        using MemoryStream ms = new();
        XmlSerializer serializer = new(typeof(PathObject));
        string path = "folder1/folder2/file.txt";
        PathObject obj1 = path.ToFilePath();
        serializer.Serialize(ms, obj1);

        ms.Seek(0, SeekOrigin.Begin);
        ms.Seek(0, SeekOrigin.Begin);
        PathObject? obj2N = (PathObject?)serializer.Deserialize(ms);
        if (obj2N is null) {
            Assert.Fail();
            return;
        }
        PathObject obj2 = obj2N.Value;
        
        Assert.AreEqual(obj1.IsDirectory, obj2.IsDirectory);
        Assert.AreEqual(obj1.IsFile, obj2.IsFile);
        Assert.AreEqual(obj1.IsAbsolute, obj2.IsAbsolute);
        Assert.AreEqual(obj1.Filename, obj2.Filename);
        Assert.AreEqual(obj1.Extension, obj2.Extension);
        CollectionAssert.AreEqual(obj1.Parts.ToArray(), obj2.Parts.ToArray());
    }

    [TestMethod]
    public void TestFilePath()
    {
        string filepath = "folder1/folder2/file.txt";
        string dirpath = "folder1/folder2";
        PathObject obj1 = filepath.ToFilePath();
        PathObject obj2 = dirpath.ToDirectoryPath();
        Assert.IsTrue(obj1.Path().Equals(obj2));
    }

    [TestMethod]
    public void TestRelativizeDirectory() {
        PathObject full = "/testone/test2/inner/moreone".ToDirectoryPath();
        PathObject root = "/testone/test2".ToDirectoryPath();
        PathObject result = full.Relativize(root);
        
        Assert.IsTrue(result.IsDirectory);
        Assert.IsFalse(result.IsAbsolute);
        Assert.IsFalse(result.IsFile);
        CollectionAssert.AreEqual(new[]{"inner", "moreone"}, result.Parts);
    }
    
    [TestMethod]
    public void TestRelativizeFile() {
        PathObject full = "testone/test2/inner/file.bin".ToFilePath();
        PathObject root = "testone/test2".ToDirectoryPath();
        PathObject result = full.Relativize(root);
        
        Assert.IsFalse(result.IsDirectory);
        Assert.IsFalse(result.IsAbsolute);
        Assert.IsTrue(result.IsFile);
        CollectionAssert.AreEqual(new[]{"inner"}, result.Parts);
        Assert.AreEqual("file.bin", result.FullFileName);
    }

    [TestMethod]
    public void TestDirectoryJsonSerialization() {
        PathObject a = "test/test2/folder".ToDirectoryPath();

        JsonSerializerOptions opt = new JsonSerializerOptions() {
            Converters = { new PathJsonConverter() }
        };
        
        string result = JsonSerializer.Serialize(a, opt);

        PathObject b = JsonSerializer.Deserialize<PathObject>(result, opt);
        
        Assert.AreEqual(a,b);
    }
    
    [TestMethod]
    public void TestFileJsonSerialization() {
        PathObject a = "test/test2/folder/file.text".ToFilePath();

        JsonSerializerOptions opt = new JsonSerializerOptions() {
            Converters = { new PathJsonConverter() }
        };
        
        string result = JsonSerializer.Serialize(a, opt);

        PathObject b = JsonSerializer.Deserialize<PathObject>(result, opt);
        
        Assert.AreEqual(a,b);
    }

    [TestMethod]
    public void TestReorderedJsonSerialization() {
        string json =
            """
            {
                "isDirectory": false,
                "path": "folder/folder/file.bin"
            }
            """;
        JsonSerializerOptions opt = new JsonSerializerOptions() {
            Converters = { new PathJsonConverter() }
        };
        PathObject a = JsonSerializer.Deserialize<PathObject>(json, opt);
        
        Assert.IsFalse(a.IsDirectory);
        Assert.IsTrue(a.IsFile);
        CollectionAssert.AreEqual(new[]{"folder", "folder"}, a.Parts);
        Assert.AreEqual("file", a.Filename);
        Assert.AreEqual(".bin", a.Extension);
    }

    [TestMethod]
    public void TestChangeExtension() {
        PathObject a = "/folder/path/file.txt".ToFilePath();
        PathObject b = a.ChangeExtension(".jpg");
        Assert.AreEqual(".jpg", b.Extension);
        Assert.AreEqual("file", b.Filename);
        CollectionAssert.AreEqual(new[]{"folder", "path"}, b.Parts);
        CollectionAssert.AreEqual(a.Parts, b.Parts);
    }
    
    [TestMethod]
    public void TestChangeExtensionFromEmpty() {
        PathObject a = "/folder/path/file".ToFilePath();
        PathObject b = a.ChangeExtension(".jpg");
        Assert.AreEqual(".jpg", b.Extension);
        Assert.AreEqual("file", b.Filename);
        CollectionAssert.AreEqual(new[]{"folder", "path"}, b.Parts);
        CollectionAssert.AreEqual(a.Parts, b.Parts);
    }
    
    [TestMethod]
    public void TestChangeExtensionToEmpty() {
        PathObject a = "/folder/path/file.txt".ToFilePath();
        PathObject b = a.ChangeExtension(string.Empty);
        Assert.AreEqual(string.Empty, b.Extension);
        Assert.AreEqual("file", b.Filename);
        CollectionAssert.AreEqual(new[]{"folder", "path"}, b.Parts);
        CollectionAssert.AreEqual(a.Parts, b.Parts);
    }
    
    [TestMethod]
    public void TestChangeExtensionWithoutDot() {
        PathObject a = "/folder/path/file.txt".ToFilePath();
        PathObject b = a.ChangeExtension("tiff");
        Assert.AreEqual(".tiff", b.Extension);
        Assert.AreEqual("file", b.Filename);
        CollectionAssert.AreEqual(new[]{"folder", "path"}, b.Parts);
        CollectionAssert.AreEqual(a.Parts, b.Parts);
    }
    
}