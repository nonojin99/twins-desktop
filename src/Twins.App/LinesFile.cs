using System.IO;
using System.Text;
using Twins.App.Shell;
using Twins.Core;

namespace Twins.App;

/// <summary>실행 파일 옆의 "둥이 대사.txt". 없으면 만들고, 고치면 다시 읽는다.</summary>
internal sealed class LinesFile
{
    private const string FileName = "둥이 대사.txt";
    private DateTime _readAt;

    public LinesFile()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Environment.ProcessPath)!, FileName);
        if (!CreateIfMissing())
        {
            // 쓸 수 없는 폴더(Program Files 등)에서 켜면 내 앱 데이터 폴더에 둔다. 거기도 안 되면 기본 대사로 논다.
            Path = System.IO.Path.Combine(Log.LocalDataDir, FileName);
            CreateIfMissing();
        }
    }

    public string Path { get; }

    private bool CreateIfMissing()
    {
        try
        {
            if (!File.Exists(Path))
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                File.WriteAllText(Path, Lines.BuiltInText.ReplaceLineEndings("\r\n"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"{Path}: {ex.Message}");
            return false;
        }
    }

    /// <summary>파일이 바뀌었으면 새로 읽어 돌려준다. 그대로이거나 지금 읽을 수 없으면 null.</summary>
    public Lines? ReadIfChanged()
    {
        try
        {
            DateTime written = File.GetLastWriteTimeUtc(Path);
            if (written == _readAt || !File.Exists(Path))
            {
                return null;
            }

            string text = TextFile.Decode(File.ReadAllBytes(Path));
            _readAt = written;
            return Lines.Parse(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // 저장하는 중이면 다음에 다시 읽는다.
        }
    }
}
