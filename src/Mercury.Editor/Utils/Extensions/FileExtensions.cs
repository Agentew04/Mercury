using System;
using System.IO;
using Mercury.Engine.Common;

namespace Mercury.Editor.Utils.Extensions;

public static class FileExtensions {
    extension(File) {
        
        /// <inheritdoc cref="File.OpenRead"/>
        public static FileStream OpenRead(PathObject path) {
            if (path.IsDirectory) {
                throw new NotSupportedException("Cannot read a directory");
            }
            return File.OpenRead(path.ToString());
        }

        /// <inheritdoc cref="File.OpenWrite"/>
        public static FileStream OpenWrite(PathObject path) {
            if (path.IsDirectory) {
                throw new NotSupportedException("Cannot write a directory");
            }
            return File.OpenWrite(path.ToString());
        }

        public static FileStream Open(PathObject path, FileMode mode) {
            if (path.IsDirectory) {
                throw new NotSupportedException("Cannot open a directory");
            }
            return File.Open(path.ToString(), mode);
        }
        
        public static FileStream Open(PathObject path, FileMode mode, FileAccess access) {
            if (path.IsDirectory) {
                throw new NotSupportedException("Cannot open a directory");
            }
            return File.Open(path.ToString(), mode, access);
        }
        
        public static FileStream Open(PathObject path, FileMode mode, FileAccess access, FileShare share) {
            if (path.IsDirectory) {
                throw new NotSupportedException("Cannot open a directory");
            }
            return File.Open(path.ToString(), mode, access, share);
        }
    }

    extension(FileStream fileStream) {
        
        /// <summary>
        /// Sets the file lenght to the current position.
        /// </summary>
        public void Truncate() {
            fileStream.SetLength(fileStream.Position);
        }
    }
}