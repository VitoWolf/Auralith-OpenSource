using System.IO;
using System.Text.Json;
using System.Windows;

partial class Wolf {
 bool SignaturePreferencesCommand(string command,JsonElement payload){
  if(command!="signaturePreferencesExport"&&command!="signaturePreferencesImport")return false;
  try{
   if(command=="signaturePreferencesExport"){
    if(!payload.TryGetProperty("backup",out var backup)||backup.ValueKind!=JsonValueKind.Object||backup.GetRawText().Length>65536)throw new InvalidOperationException("Backup non valido");
    var dlg=new Microsoft.Win32.SaveFileDialog{FileName="Auralith-appearance.json",Filter="Backup impostazioni (*.json)|*.json",DefaultExt=".json",AddExtension=true};
    if(dlg.ShowDialog(this)==true){File.WriteAllText(dlg.FileName,backup.GetRawText());Send(new{type="signaturePreferencesStatus",message="Backup impostazioni esportato"});}
   }else{
    var dlg=new Microsoft.Win32.OpenFileDialog{Filter="Backup impostazioni (*.json)|*.json",CheckFileExists=true};
    if(dlg.ShowDialog(this)==true){
     if(new FileInfo(dlg.FileName).Length>65536)throw new InvalidOperationException("Backup troppo grande");
     using var doc=JsonDocument.Parse(File.ReadAllText(dlg.FileName),new JsonDocumentOptions{MaxDepth=8});
     var root=doc.RootElement;if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("format",out var fmt)||fmt.GetString()!="auralith-appearance-v1")throw new InvalidOperationException("Formato backup non riconosciuto");
     if(MessageBox.Show("Applicare le impostazioni grafiche e prestazionali del backup? Non verranno importate credenziali, file audio o dati personali.", "Auralith Signature",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return true;
     Send(new{type="signaturePreferencesRestore",backup=root.Clone()});
    }
   }
  }catch(Exception ex){Send(new{type="signaturePreferencesStatus",message=ex.Message});}
  return true;
 }
}
