import Foundation
import AVFoundation
import CoreMedia
import AudioToolbox

// Downloads only an explicitly authorized original HTTPS file, not a provider stream cache.
final class SignatureNoRedirect: NSObject, URLSessionTaskDelegate {
 func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
  completionHandler(nil)
 }
}

enum SignatureOfflineAudio {
 static let maxBytes = 512 * 1024 * 1024
 private static func fail(_ message: String) -> NSError {
  NSError(domain:"AuralithOffline",code:1,userInfo:[NSLocalizedDescriptionKey:message])
 }
 static func suffix(_ contentType: String, _ pathExtension: String) -> String? {
  switch contentType.lowercased().split(separator:";").first.map(String.init) ?? "" {
  case "audio/flac","audio/x-flac": return "flac"
  case "audio/mpeg","audio/mp3": return "mp3"
  case "audio/mp4","audio/x-m4a","audio/alac": return "m4a"
  case "audio/aac","audio/aacp": return "aac"
  case "audio/wav","audio/x-wav","audio/wave": return "wav"
  case "audio/aiff","audio/x-aiff": return "aiff"
  case "audio/ogg","application/ogg","audio/opus": return pathExtension.lowercased()=="opus" ? "opus":"ogg"
  case "application/octet-stream":
   let ext = pathExtension.lowercased()
   return ["flac","mp3","m4a","aac","wav","aiff","aif","ogg","opus","caf"].contains(ext) ? ext:nil
  default: return nil
  }
 }
 static func save(_ url: URL, root: URL, id: UUID, progress: @escaping @Sendable (Int64,Int64)->Void) async throws -> String {
  guard let parts=URLComponents(url:url,resolvingAgainstBaseURL:false),parts.scheme?.lowercased()=="https",let host=parts.host,!host.isEmpty,parts.user==nil,parts.password==nil,parts.fragment==nil else{throw fail("URL HTTPS non valido")}
  let config=URLSessionConfiguration.ephemeral
  config.timeoutIntervalForRequest=20
  config.timeoutIntervalForResource=600
  config.urlCache=nil
  config.httpCookieStorage=nil
  config.httpShouldSetCookies=false
  let delegate=SignatureNoRedirect()
  let session=URLSession(configuration:config,delegate:delegate,delegateQueue:nil)
  defer{session.invalidateAndCancel()}
  var request=URLRequest(url:url)
  request.setValue("identity",forHTTPHeaderField:"Accept-Encoding")
  let (bytes,response)=try await session.bytes(for:request)
  guard let http=response as? HTTPURLResponse,(200...299).contains(http.statusCode),let ext=suffix(http.value(forHTTPHeaderField:"Content-Type") ?? "",url.pathExtension) else{throw fail("La sorgente non offre un file audio scaricabile")}
  let expected=response.expectedContentLength
  guard expected<0 || (expected>0 && expected<=Int64(maxBytes)) else{throw fail("File troppo grande")}
  let filename=id.uuidString+"."+ext
  let destination=root.appendingPathComponent(filename)
  let temporary=root.appendingPathComponent(".partial-"+filename)
  guard !FileManager.default.fileExists(atPath:destination.path),FileManager.default.createFile(atPath:temporary.path,contents:nil) else{throw fail("Impossibile creare file offline")}
  var published=false
  defer{if !published{try? FileManager.default.removeItem(at:temporary)}}
  let handle=try FileHandle(forWritingTo:temporary)
  var closed=false
  defer{if !closed{try? handle.close()}}
  var buffer=Data();buffer.reserveCapacity(65536)
  var total:Int64=0
  var last=Date.distantPast
  for try await byte in bytes{
   try Task.checkCancellation()
   total+=1
   guard total<=Int64(maxBytes) else{throw fail("File troppo grande")}
   buffer.append(byte)
   if buffer.count>=65536{
    try handle.write(contentsOf:buffer);buffer.removeAll(keepingCapacity:true)
    if Date().timeIntervalSince(last)>0.25{last=Date();progress(total,expected)}
   }
  }
  if !buffer.isEmpty{try handle.write(contentsOf:buffer)}
  try handle.close();closed=true
  guard total>0,expected<0 || total==expected else{throw fail("Download incompleto")}
  try Task.checkCancellation()
  let asset=AVURLAsset(url:temporary)
  let playable=try await asset.load(.isPlayable)
  let audio=try await asset.loadTracks(withMediaType:.audio)
  guard playable,!audio.isEmpty else{throw fail("File audio non riproducibile su questo dispositivo")}
  try Task.checkCancellation()
  try FileManager.default.moveItem(at:temporary,to:destination)
  published=true
  progress(total,total)
  return filename
 }

 static func quality(_ asset: AVAsset) async -> String {
  do{
   guard let track=try await asset.loadTracks(withMediaType:.audio).first else{return "Qualità audio non disponibile"}
   let descriptions=try await track.load(.formatDescriptions)
   guard let format=descriptions.first else{return "Qualità audio non disponibile"}
   let code=CMFormatDescriptionGetMediaSubType(format)
   let name:String
   switch code{
   case kAudioFormatFLAC:name="FLAC · Lossless"
   case kAudioFormatAppleLossless:name="ALAC · Lossless"
   case kAudioFormatLinearPCM:name="PCM"
   case kAudioFormatMPEG4AAC,kAudioFormatMPEG4AAC_HE,kAudioFormatMPEG4AAC_HE_V2:name="AAC"
   case kAudioFormatMPEGLayer3:name="MP3"
   case kAudioFormatOpus:name="Opus"
   default:name="Audio"
   }
   var fields=[name]
   if let pointer=CMAudioFormatDescriptionGetStreamBasicDescription(format){
    let info=pointer.pointee
    if info.mSampleRate>0 && info.mSampleRate.isFinite{fields.append(String(format:"%.1f kHz",info.mSampleRate/1000))}
    if info.mChannelsPerFrame>0{fields.append("\(info.mChannelsPerFrame) ch")}
    if info.mBitsPerChannel>0 && code==kAudioFormatLinearPCM{fields.append("\(info.mBitsPerChannel) bit")}
   }
   let bitrate=try? await track.load(.estimatedDataRate)
   if let rate=bitrate,rate.isFinite,rate>0,rate<100_000_000{fields.append("~\(Int(rate/1000)) kbps")}
   return fields.joined(separator:" · ")
  }catch{return "Qualità audio non disponibile"}
 }
}
