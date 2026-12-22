using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Schema;
using System.Xml.Serialization;

namespace Mercury.Editor.Extensions;

public static class PathExtensions {
    /// <param name="path"></param>
    extension(string path) {
        /// <summary>
        /// Creates a object that represents a directory path.
        /// </summary>
        /// <returns>The object representing the path</returns>
        public PathObject ToDirectoryPath() {
            bool root = Path.IsPathFullyQualified(path) || Path.IsPathRooted(path);

            if (path.EndsWith("/") || path.EndsWith("\\")) {
                path  = path[..^1];
            }
            
            char[] delims = ['/','\\'];
            string[] entries = path.Split(delims, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            string dirName = entries.Length > 0 ? entries[^1] : string.Empty;
            return new PathObject {
                Filename = string.Empty,
                DirectoryName = dirName,
                IsAbsolute = root,
                IsFile = false,
                Parts = [..entries],
                Extension = string.Empty
            };
        }

        /// <summary>
        /// Creates a file path object from its string representation.
        /// </summary>
        /// <returns>The object representing the path</returns>
        public PathObject ToFilePath() {
            if (path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith(Path.AltDirectorySeparatorChar)) {
                throw new NotSupportedException("A filepath cant end with a directory separator");
            }
        
            int lastIndex = path.LastIndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
            string file = Path.GetFileName(path);
            if (lastIndex == -1) {
                return "".ToDirectoryPath().File(file);
            }
            PathObject folder = path[..lastIndex].ToDirectoryPath();
            return folder.File(file);
        }
    }
}

/// <summary>
/// Object that represents a path. Can be a file or a directory.
/// </summary>
/// <remarks>Normally you create one with <see cref="PathExtensions.ToDirectoryPath"/>
/// or <see cref="PathExtensions.ToFilePath"/>.</remarks>
public readonly struct PathObject : IXmlSerializable, IEquatable<PathObject> {
    
    /// <summary>
    /// The folder parts of this path.
    /// </summary>
    public required ImmutableArray<string> Parts { get; init; }
    
    /// <summary>
    /// Wether this path is rooted or is relative.
    /// </summary>
    public required bool IsAbsolute { get; init; }
    
    /// <summary>
    /// Wether this path is a file or not.
    /// </summary>
    public required bool IsFile { get; init; }
    
    /// <summary>
    /// The filename without the extension.
    /// </summary>
    public required string Filename { get; init; }
    
    /// <summary>
    /// The extension including the dot. 
    /// </summary>
    public required string Extension { get; init; }
    
    /// <summary>
    /// The name of the directory or <see cref="string.Empty"/> if
    /// <see cref="IsDirectory"/> is false.
    /// </summary>
    public required string DirectoryName { get; init; }

    #region Computed Properties

    /// <summary>
    /// Returns the file name with extension.
    /// </summary>
    public string FullFileName => Filename + Extension;

    /// <summary>
    /// Returns the name of the main object of this path. If it is a directory path, returns the last folder name.
    /// If it is a file, returns the name of the file, including extension (same as <see cref="FullFileName"/>).
    /// </summary>
    public string Name => IsDirectory ? DirectoryName : FullFileName;

    /// <summary>
    /// Wether this path is a directory or not.
    /// </summary>
    public bool IsDirectory => !IsFile;

    #endregion

    public static readonly PathObject Empty = new() {
        Parts = [],
        IsFile = false,
        Filename = string.Empty,
        Extension = string.Empty,
        IsAbsolute = false,
        DirectoryName = string.Empty
    };

    /// <summary>
    /// Returns the string representation of this path.
    /// </summary>
    /// <remarks>On relative paths: if the platform is linux, adds a preceding <see cref="System.IO.Path.DirectorySeparatorChar"/>.
    /// On Windows it does not because first elemento of <see cref="Parts"/> is a drive letter.</remarks>
    /// <returns></returns>
    public override string ToString() {

        if (Parts.IsDefault) {
            return "";
        }
        
        StringBuilder sb = new();
        if (IsAbsolute) {
            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) {
                sb.Append(System.IO.Path.DirectorySeparatorChar);
            } 
        }

        foreach(string part in Parts) {
            sb.Append(part);
            sb.Append(System.IO.Path.DirectorySeparatorChar);
        }

        if (IsFile) {
            sb.Append(FullFileName);
        }

        return sb.ToString();
    }
    
    /// <summary>
    /// Creates a new path with a folder appended at the end.
    /// </summary>
    /// <param name="newPart">The name of the new folder</param>
    /// <returns>The new path</returns>
    /// <exception cref="NotSupportedException">Thrown if the current path is a file</exception>
    public PathObject Folder(string newPart) => Folders(newPart);
    
    /// <summary>
    /// Appends an ordered collection of new folders. 
    /// </summary>
    /// <param name="newParts">The folders to append</param>
    /// <returns>The new path</returns>
    /// <exception cref="NotSupportedException">Thrown if the current path is a file</exception>
    public PathObject Folders(params string[] newParts) {
        if (!IsDirectory || IsFile) {
            throw new NotSupportedException("Cannot append new folder on a file");
        }
        ImmutableArray<string> parts2 = Parts.AddRange(newParts);
        return new PathObject {
            Filename = string.Empty,
            DirectoryName = parts2[^1],
            Parts = parts2,
            IsFile = false,
            IsAbsolute = IsAbsolute,
            Extension = string.Empty
        };
    }

    /// <summary>
    /// Appends two paths together.
    /// </summary>
    /// <param name="other">The path to append to the right side</param>
    /// <returns>The new path</returns>
    /// <exception cref="NotSupportedException">Thrown if the left side is a file or the right side is absolute.</exception>
    public PathObject Append(PathObject other) {
        if (other.IsAbsolute) {
            throw new NotSupportedException("Cannot append a rooted path to another");
        }

        if (IsFile) {
            throw new NotSupportedException("Cannot append a path to a file");
        }

        PathObject newfolder = Folders(other.Parts.ToArray());
        return other.IsFile ? newfolder.File(other.FullFileName) : newfolder;
    }

    /// <summary>
    /// Appends two files.
    /// </summary>
    public static PathObject operator +(PathObject lhs, PathObject rhs) => lhs.Append(rhs);
    public static PathObject operator -(PathObject lhs, PathObject rhs) => lhs.Relativize(rhs);
    //public void operator -=(PathObject other) => only on C# 14
    
    /// <summary>
    /// Creates a new file on the given path.
    /// </summary>
    /// <param name="filename">The complete name of the file</param>
    /// <returns>The path to the file</returns>
    /// <exception cref="NotSupportedException">If the current path is already an file</exception>
    public PathObject File(string filename) {
        if (!IsDirectory || IsFile) {
            throw new NotSupportedException("Cannot append a file to a file path");
        }

        int dotindex = filename.LastIndexOf('.');
        string extension = dotindex == -1 ? string.Empty : filename[dotindex..];
        string name = dotindex == -1 ? filename : filename[..dotindex];

        return new PathObject() {
            IsFile = true,
            DirectoryName = string.Empty,
            Filename = name,
            Parts = Parts,
            IsAbsolute = IsAbsolute,
            Extension = extension
        };
    }

    /// <summary>
    /// Creates a new file on the given path.
    /// </summary>
    /// <param name="filename">The name of the file without the extension</param>
    /// <param name="extension">The extension of the file with or without the leading dot</param>
    /// <returns>The path to the file</returns>
    public PathObject File(string filename, string extension) {
        return extension.StartsWith('.') ? File(filename + extension) : File(filename + '.' + extension);
    }

    /// <summary>
    /// Returns a copy of the current path, but with its relative property set as false.
    /// </summary>
    /// <returns></returns>
    public PathObject AsRelative() {
        return this with {
            IsAbsolute = false
        };
    }

    /// <summary>
    /// Returns the path of the current path. If this is a directory, returns itself. If it's
    /// a file, returns the folder containing this file.
    /// </summary>
    /// <returns>A folder path</returns>
    /// <exception cref="NotSupportedException">Thrown if the path is a file and the filename is empty</exception>
    public PathObject Path()
    {
        if (IsDirectory || !IsFile)
        {
            return this;
        }
        if (string.IsNullOrEmpty(Filename))
        {
            throw new NotSupportedException("Cannot get path from a file without a name");
        }

        return new PathObject
        {
            IsFile = false,
            Filename = string.Empty,
            Extension = string.Empty,
            IsAbsolute = IsAbsolute,
            DirectoryName = Parts[^1],
            Parts = Parts
        };
    }

    /// <summary>
    /// Subtracts one path from another. Useful to extract a relative path and place on another root.
    /// </summary>
    /// <param name="root">The root to remove from the current path</param>
    /// <returns>The new relative path</returns>
    /// <exception cref="NotSupportedException">Thrown if <see cref="root"/> has incompatible parts with
    /// the current, or it's not a folder</exception>
    public PathObject Relativize(PathObject root) {
        if (root.Parts.Length > Parts.Length) {
            throw new NotSupportedException("Root path cannot contain more parts than fullpath");
        }

        if (root.IsFile || !root.IsDirectory) {
            throw new NotSupportedException("Root path must be a folder");
        }
        for (int i = 0; i < root.Parts.Length; i++) {
            if (Parts[i] != root.Parts[i]) {
                throw new NotSupportedException(
                    $"On of the prefix parts doesn't match! Expected: {Parts[i]} on {nameof(root)}. Got: {root.Parts[i]}");
            }
        }
        return this with { IsAbsolute = false, Parts = Parts[root.Parts.Length..] };
    }

    public PathObject SanitizeFilename() {
        if (!IsFile) {
            throw new NotSupportedException("Can only sanitize names of files, not directories");
        }
        
        string filename = FullFileName;
        StringBuilder sb = new();
        char[] banned = System.IO.Path.GetInvalidFileNameChars();
        foreach (char c in filename) {
            if (banned.Contains(c)) {
                sb.Append('_');
            }
            else {
                sb.Append(c);
            }
        }

        return Path().File(sb.ToString());
    }

    /// <summary>
    /// Changes the file's extension. 
    /// </summary>
    /// <remarks>
    /// Does <b>not</b> move the real file to the new location.
    /// </remarks>
    /// <param name="newExtension"></param>
    /// <returns></returns>
    public PathObject ChangeExtension(string newExtension) {
        if (!IsFile) {
            throw new NotSupportedException("Can only change the extension from a file, not a folder.");
        }

        if (!string.IsNullOrWhiteSpace(newExtension) && !newExtension.StartsWith('.')) {
            newExtension = "." + newExtension;
        }

        newExtension = newExtension.Trim();

        return new PathObject() {
            Parts = Parts,
            IsFile = true,
            DirectoryName = string.Empty,
            IsAbsolute = IsAbsolute,
            Filename = Filename,
            Extension = newExtension
        };
    }
    
    #region XML

    public XmlSchema GetSchema() => null!;

    public void ReadXml(XmlReader reader)
    {
        bool isDir = bool.Parse(reader.MoveToAttribute("directory") ? reader.Value : "false");
        string path = reader.MoveToAttribute("path") ? reader.Value : string.Empty;
        reader.Skip();

        PathObject obj = isDir ? path.ToDirectoryPath() : path.ToFilePath();

        Unsafe.AsRef(in this) = obj;
    }

    public void WriteXml(XmlWriter writer)
    {
        writer.WriteAttributeString("directory", IsDirectory.ToString());
        writer.WriteAttributeString("path", ToString());
    }
    
    #endregion

    #region  Equals

    public bool Equals(PathObject other) {
        if (other.Parts.IsDefault || Parts.IsDefault) return false;
        if (other.Parts.Length != Parts.Length) return false;
        if (other.IsAbsolute != IsAbsolute) return false;
        if (other.IsDirectory != IsDirectory) return false;
        if (other.IsFile != IsFile) return false;
        if (IsFile && (other.Filename != Filename || other.Extension != Extension)) return false;
        return Parts.SequenceEqual(other.Parts);
    }
    
    public bool Equals(PathObject? other) {
        return other is not null && Equals(other.Value);
    }

    public override bool Equals(object? obj) {
        return obj is PathObject other && Equals(other);
    }
    
    /// <summary>
    /// Compares two paths using the <see cref="Equals(Mercury.Editor.Extensions.PathObject)"/> method.
    /// </summary>
    public static bool operator ==(PathObject lhs, PathObject rhs) => lhs.Equals(rhs);
    
    /// <summary>
    /// Compares two paths using the <see cref="Equals(Mercury.Editor.Extensions.PathObject)"/> method.
    /// </summary>
    public static bool operator !=(PathObject lhs, PathObject rhs) => !lhs.Equals(rhs);
    
    public override int GetHashCode() {
        return HashCode.Combine(Parts, IsAbsolute, IsDirectory, IsFile, Filename, Extension);
    }
    
    #endregion

    #region IO Interactions

    /// <summary>
    /// Checks if the path exists. If the path is a directory, calls <see cref="Directory.Exists"/>. If
    /// the path is a file, calls <see cref="File.Exists"/>.
    /// </summary>
    /// <param name="path">The path to check</param>
    /// <returns>Whether the path exists or not in the disk</returns>
    public bool Exists() {
        return IsFile ? System.IO.File.Exists(ToString()) : Directory.Exists(ToString());
    }

    /// <summary>
    /// Deletes an entire path. If the path is a directory, deletes recursively.
    /// </summary>
    /// <param name="path">The path to be deleted</param>
    /// <exception cref="IOException">Thrown when a file could not be deleted from a directory</exception>
    public void Delete() {
        if (IsFile) {
            System.IO.File.Delete(ToString());
            return;
        }
        Directory.Delete(ToString(), true);
    }

    /// <summary>
    /// Creates a file or folder in the specified place.
    /// </summary>
    /// <remarks>
    /// If the file or folder already exists, doesn't do anything.
    /// </remarks>
    public void Create() {
        if (IsFile) {
            if (!Exists()) {
                System.IO.File.Create(ToString()).Close();
            }
        }
        else {
            Directory.CreateDirectory(ToString());
        }
    }

    /// <summary>
    /// Moves a file or a folder to a new location.
    /// </summary>
    /// <param name="destination"></param>
    public void Move(PathObject destination) {
        if (IsFile) {
            if (!Exists()) {
                throw new InvalidOperationException("Source file for move operation does not exist.");
            }

            PathObject targetFilename = destination.IsFile ? destination : destination.File(Filename, Extension);
            PathObject targetFolder = targetFilename.Path();
            if (!targetFolder.Exists()) {
                targetFolder.Create();
            }
            
            System.IO.File.Move(ToString(), targetFilename.ToString());
        }
        else {
            throw new NotImplementedException("Can move folders yet");
        }
    }

    /// <summary>
    /// Enumerates all system entries in a folder.
    /// </summary>
    /// <returns>An enumerator that returns all entries</returns>
    /// <exception cref="InvalidOperationException">If the current path is a file or
    /// an invalid entry is found</exception>
    public IEnumerator<PathObject> GetEnumerator() {
        if (IsFile || !IsDirectory) {
            throw new InvalidOperationException("Only folder enumeration is possible. File enumeration is forbidden");
        }

        IEnumerable<string> files = Directory.EnumerateFileSystemEntries(ToString());
        foreach (string fullPath in files) {
            bool isFile = System.IO.File.Exists(fullPath);
            bool isDirectory = Directory.Exists(fullPath);
            if (isFile && isDirectory) {
                throw new InvalidOperationException(
                    "Found a entry that is a file and a directory. How is this possible?");
            }

            string name = System.IO.Path.GetFileName(fullPath);

            PathObject entry = isDirectory ? Folder(name) : File(name);
            yield return entry;
        }
    }

    #endregion
    
}

public class PathJsonConverter : JsonConverter<PathObject> {
    public override PathObject Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) {
        if (reader.TokenType != JsonTokenType.StartObject) {
            throw new JsonException();
        }
        reader.Read();

        bool foundPath = false;
        string? path = "";
        bool foundDir = false;
        bool dir = false;
        
        if (reader.TokenType != JsonTokenType.PropertyName) {
            throw new JsonException();
        }
        string? propName = reader.GetString();

        reader.Read();
        switch (propName) {
            case "path":
                foundPath = true;
                path = reader.GetString() ?? throw new JsonException();
                break;
            case "isDirectory":
                foundDir = true;
                dir = reader.GetBoolean();
                break;
            default:
                throw new JsonException();
        }
        
        reader.Read();
        if (reader.TokenType != JsonTokenType.PropertyName) {
            throw new JsonException();
        }

        propName = reader.GetString();
        reader.Read();
        switch (propName) {
            case "path":
                foundPath = true;
                path = reader.GetString() ?? throw new JsonException();
                break;
            case "isDirectory":
                foundDir = true;
                dir = reader.GetBoolean();
                break;
            default:
                throw new JsonException();
        }

        reader.Read();
        if (reader.TokenType != JsonTokenType.EndObject) {
            throw new JsonException();
        }

        if (!foundDir || !foundPath) {
            throw new JsonException();
        }

        if (path is null) {
            throw new JsonException();
        }

        return dir ? path.ToDirectoryPath() : path.ToFilePath();
    }

    public override void Write(Utf8JsonWriter writer, PathObject value, JsonSerializerOptions options) {
        writer.WriteStartObject();
        writer.WritePropertyName("path");
        writer.WriteStringValue(value.ToString());
        writer.WritePropertyName("isDirectory");
        writer.WriteBooleanValue(value.IsDirectory);
        writer.WriteEndObject();
    }
}