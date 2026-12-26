using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Pokloni
{
    // Append only at meaningful events. Close the file after each write so
    // the last event is available even when the program is still running.
    sealed class RunLog
    {
        readonly string path;

        public RunLog(string path) { this.path = path; }

        public static string Describe(Exception error)
        {
            string message = string.IsNullOrWhiteSpace(error.Message) ? "bez poruke" : error.Message;
            return error.GetType().Name + " (0x" + error.HResult.ToString("X8") + ") " + message;
        }

        public bool Write(string message, Exception error = null)
        {
            try
            {
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
                    + " | " + message;
                if (error != null)
                    line += " | " + Describe(error) + Environment.NewLine + error.ToString();
                File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }
    }
}
