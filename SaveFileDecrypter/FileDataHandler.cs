using System.Text.Json;

namespace SaveFileDecrypter;

public class FileDataHandler
{
  private string dataDirPath = "";
  private string dataFileName = "";
  private bool useEncryption;
  public readonly string encryptionCodeWord = "RaTcOnSpIraCy";
  private readonly JsonSerializerOptions _serializerOptions;

  public FileDataHandler(string dataDirPath, string dataFileName, bool useEncryption)
  {
    this.dataDirPath = dataDirPath;
    this.dataFileName = dataFileName;
    this.useEncryption = useEncryption;
    _serializerOptions = new JsonSerializerOptions
    {
      IncludeFields = true,
      PropertyNameCaseInsensitive = true
    };
  }

  public GameData Load()
  {
    var path = Path.Combine(this.dataDirPath, this.dataFileName);
    GameData? gameData = null;
    if (File.Exists(path))
    {
      try
      {
        string str = "";
        using (FileStream fileStream = new FileStream(path, FileMode.Open))
        {
          using (StreamReader streamReader = new StreamReader((Stream) fileStream))
            str = streamReader.ReadToEnd();
        }
        if (this.useEncryption)
          str = this.EncryptDecrypt(str);
        gameData = JsonSerializer.Deserialize<GameData>(str);
      }
      catch (Exception ex)
      {
        Console.WriteLine((object) ("Erreur pendant le load du data: \n" + ex?.ToString()));
      }
    }
    return gameData;
  }

  public void Save(GameData data)
  {
    var path = Path.Combine(this.dataDirPath, this.dataFileName);
    try
    {
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      string data1 = JsonSerializer.Serialize(data);
      if (this.useEncryption)
        data1 = this.EncryptDecrypt(data1);
      using (FileStream fileStream = new FileStream(path, FileMode.Create))
      {
        using (StreamWriter streamWriter = new StreamWriter((Stream) fileStream))
          streamWriter.Write(data1);
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine((object) ("Il y a eu une erreur pendant l'enregistrement du data: " + path + "\n" + ex?.ToString()));
    }
  }

  private string EncryptDecrypt(string data)
  {
    var str = "";
    for (var index = 0; index < data.Length; ++index)
      str += ((char) ((uint) data[index] ^ (uint) this.encryptionCodeWord[index % this.encryptionCodeWord.Length])).ToString();
    return str;
  }
}