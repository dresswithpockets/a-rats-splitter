var input = "input.rat";
var output = "output.json";

var encryptedData = await File.ReadAllTextAsync(input);
var decryptedData = EncryptDecrypt(encryptedData);
await File.WriteAllTextAsync(output, decryptedData);

/*var encryptionHandler = new SaveFileDecrypter.FileDataHandler(".", input, true);
var gameData = encryptionHandler.Load();

var saveHandler = new SaveFileDecrypter.FileDataHandler(".", output, false);
saveHandler.Save(gameData);*/

string EncryptDecrypt(string data)
{
    const string codeWord = "RaTcOnSpIraCy";
    var str = "";
    for (var index = 0; index < data.Length; ++index)
        str += (char)((uint)data[index] ^ codeWord[index % codeWord.Length]);
    return str;
}