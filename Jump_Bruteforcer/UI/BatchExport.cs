using System.IO;
using System.Text;

namespace Jump_Bruteforcer.UI;

internal sealed class BatchExport(string root)
{
    public string Folder { get; } = Path.Combine(root, $"Batch {DateTime.Now:yyyy-MM-dd HHmmss}-{Guid.NewGuid().ToString("N")[..8]}");

    // Each pair has one stem. Reserve both files before writing either and
    // clean up only files created by this attempt if rendering or writing fails.
    public void Save(string room, string macro, Action<Stream> render)
    {
        Directory.CreateDirectory(Folder);
        for (int number = 1; ; number++)
        {
            string stem = Path.Combine(Folder, number == 1 ? room : $"{room} ({number})");
            string text = stem + ".txt", image = stem + ".png";
            if (File.Exists(text) || File.Exists(image)) continue;
            bool createdText = false, createdImage = false;
            try
            {
                using var txt = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                createdText = true;
                using var png = new FileStream(image, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                createdImage = true;
                render(png);
                txt.Write(Encoding.UTF8.GetBytes(macro));
                return;
            }
            catch
            {
                if (createdImage) File.Delete(image);
                if (createdText) File.Delete(text);
                throw;
            }
        }
    }
}
