using System.Text.Json;
using System.Text.RegularExpressions;
using QRCoder;
partial class Wolf {
 static string SignatureInvite(string address,string code){
  if(address.Length>512||!Uri.TryCreate(address,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!string.IsNullOrEmpty(uri.UserInfo)||uri.AbsolutePath!="/"||!string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment)||!Regex.IsMatch(code,@"\A[A-F0-9]{16}\z"))throw new InvalidOperationException("Invito HTTPS non valido");
  return uri.GetLeftPart(UriPartial.Authority)+"/#pair="+code;
 }
 static byte[] SignatureQrPng(string url){using var generator=new QRCodeGenerator();using var data=generator.CreateQrCode(url,QRCodeGenerator.ECCLevel.Q);using var qr=new PngByteQRCode(data);return qr.GetGraphic(6);}
 void SignaturePairQr(JsonElement r){string code=FS(r,"code");int request=r.TryGetProperty("request",out var token)&&token.TryGetInt32(out int n)?n:0;try{var png=SignatureQrPng(SignatureInvite(FS(r,"base"),code));Send(new{type="signaturePairQr",request,code,image="data:image/png;base64,"+Convert.ToBase64String(png)});}catch(Exception){Send(new{type="signaturePairQr",request,code,error="QR non disponibile"});}}
 static void VerifySignatureQr(){var url=SignatureInvite("https://example.com","0123456789ABCDEF");if(url!="https://example.com/#pair=0123456789ABCDEF")throw new InvalidOperationException("QR URL invalid");var png=SignatureQrPng(url);if(!png.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))throw new InvalidOperationException("QR PNG invalid");bool rejected=false;try{SignatureInvite("http://example.com","0123456789ABCDEF");}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new InvalidOperationException("QR insecure origin accepted");}
}
