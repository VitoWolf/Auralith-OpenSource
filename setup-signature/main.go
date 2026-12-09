package main

import (
	"archive/zip"
	"bytes"
	"context"
	_ "embed"
	"encoding/json"
	"flag"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"regexp"
	"strconv"
	"strings"
	"syscall"
	"time"

	"unsafe"
)

//go:embed source.zip
var embedded []byte
var root, app, previous string
var logFile *os.File

func log(s string) {
	fmt.Println(s)
	if logFile != nil {
		fmt.Fprintln(logFile, time.Now().Format(time.RFC3339), s)
	}
}
func dialog(s string, flags uintptr) uintptr {
	p, _ := syscall.UTF16PtrFromString(s)
	t, _ := syscall.UTF16PtrFromString("Auralith Signature Setup")
	r, _, _ := syscall.NewLazyDLL("user32.dll").NewProc("MessageBoxW").Call(0, uintptr(unsafe.Pointer(p)), uintptr(unsafe.Pointer(t)), flags)
	return r
}
func replaceFile(src, dst string) error {
	a, _ := syscall.UTF16PtrFromString(src)
	b, _ := syscall.UTF16PtrFromString(dst)
	r, _, e := syscall.NewLazyDLL("kernel32.dll").NewProc("MoveFileExW").Call(uintptr(unsafe.Pointer(a)), uintptr(unsafe.Pointer(b)), 9)
	if r == 0 {
		return e
	}
	return nil
}
func exists(p string) bool { _, e := os.Stat(p); return e == nil }
func copyFile(src, dst string) error {
	f, e := os.Open(src)
	if e != nil {
		return e
	}
	defer f.Close()
	o, e := os.Create(dst)
	if e != nil {
		return e
	}
	_, e = io.Copy(o, f)
	c := o.Close()
	if e != nil {
		return e
	}
	return c
}
func waitPID(pid int) error {
	if pid <= 0 {
		return nil
	}
	h, e := syscall.OpenProcess(0x00100000, false, uint32(pid))
	if e != nil {
		if e == syscall.Errno(87) {
			return nil
		}
		return e
	}
	defer syscall.CloseHandle(h)
	r, e := syscall.WaitForSingleObject(h, 20000)
	if r != 0 {
		return fmt.Errorf("Auralith non si e chiuso: %v", e)
	}
	return nil
}
func ensureClosed() error {
	check := exec.Command("tasklist.exe", "/FI", "IMAGENAME eq AuralithSignaturePreview.exe", "/FO", "CSV", "/NH")
	check.SysProcAttr = &syscall.SysProcAttr{HideWindow: true, CreationFlags: 0x08000000}
	out, e := check.Output()
	if e != nil {
		return e
	}
	if strings.Contains(strings.ToLower(string(out)), `"auralithsignaturepreview.exe"`) {
		return fmt.Errorf("Chiudi Auralith anche dalla barra di sistema e riprova")
	}
	return nil
}
func unpack(data []byte, dst string) (string, error) {
	z, e := zip.NewReader(bytes.NewReader(data), int64(len(data)))
	if e != nil {
		return "", e
	}
	var total uint64
	var proj string
	for _, f := range z.File {
		n := strings.ReplaceAll(f.Name, "\\", "/")
		parts := strings.Split(n, "/")
		for _, p := range parts {
			if p == ".." || strings.Contains(p, ":") {
				return "", fmt.Errorf("Percorso ZIP non valido")
			}
		}
		if strings.HasPrefix(n, "/") || f.Mode()&os.ModeSymlink != 0 {
			return "", fmt.Errorf("Voce ZIP non valida")
		}
		total += f.UncompressedSize64
		if total > 1_000_000_000 {
			return "", fmt.Errorf("Archivio troppo grande")
		}
		path := filepath.Join(dst, filepath.FromSlash(n))
		if f.FileInfo().IsDir() {
			if e = os.MkdirAll(path, 0755); e != nil {
				return "", e
			}
			continue
		}
		if e = os.MkdirAll(filepath.Dir(path), 0755); e != nil {
			return "", e
		}
		r, e := f.Open()
		if e != nil {
			return "", e
		}
		w, e := os.OpenFile(path, os.O_CREATE|os.O_EXCL|os.O_WRONLY, 0644)
		if e != nil {
			r.Close()
			return "", e
		}
		_, e = io.Copy(w, io.LimitReader(r, int64(f.UncompressedSize64)+1))
		ce := w.Close()
		r.Close()
		if e != nil {
			return "", e
		}
		if ce != nil {
			return "", ce
		}
		if filepath.Base(path) == "Auralith.csproj" {
			if proj != "" {
				return "", fmt.Errorf("Piu progetti nel pacchetto")
			}
			proj = path
		}
	}
	return proj, nil
}
func version(s string) ([4]int, error) {
	var v [4]int
	p := strings.Split(s, ".")
	if len(p) < 2 || len(p) > 4 {
		return v, fmt.Errorf("Versione non valida")
	}
	for i, x := range p {
		n, e := strconv.Atoi(x)
		if e != nil || n < 0 {
			return v, fmt.Errorf("Versione non valida")
		}
		v[i] = n
	}
	return v, nil
}
func newer(a, b string) bool {
	x, e := version(a)
	y, f := version(b)
	if e != nil || f != nil {
		return false
	}
	for i := range x {
		if x[i] != y[i] {
			return x[i] > y[i]
		}
	}
	return false
}
// The old app can leave WebView2 handles or an inherited working directory alive.
func renameWithRetry(src,dst string) error {
 deadline:=time.Now().Add(90*time.Second)
 var last error
 for {
  last=os.Rename(src,dst)
  if last==nil{return nil}
  if time.Now().After(deadline){return fmt.Errorf("File ancora occupati dopo 90 secondi; installazione annullata senza forzare processi: %w",last)}
  time.Sleep(500*time.Millisecond)
 }
}
// Preserve the old relay snapshot before rotating installer rollback folders.
// Never replace an existing canonical user archive.
func preserveConnectData() error {
 dest:=filepath.Join(root,"Data","Connect","relay.json")
 if exists(dest){return nil}
 for _,base:=range []string{app,previous}{
  src:=filepath.Join(base,"ConnectRelay","auralith-connect-data","relay.json")
  st,e:=os.Stat(src);if os.IsNotExist(e){continue};if e!=nil{return e}
  if !st.Mode().IsRegular()||st.Size()<=0||st.Size()>128*1024*1024{return fmt.Errorf("Archivio Connect precedente non valido: %s",src)}
  raw,e:=os.ReadFile(src);if e!=nil{return e}
  var snapshot struct{Version int `json:"version"`;Accounts []json.RawMessage `json:"accounts"`}
  if e=json.Unmarshal(raw,&snapshot);e!=nil||snapshot.Version!=1||snapshot.Accounts==nil||len(snapshot.Accounts)>100{return fmt.Errorf("Archivio Connect precedente non valido: %s",src)}
  if e=os.MkdirAll(filepath.Dir(dest),0700);e!=nil{return e}
  tmp,e:=os.CreateTemp(filepath.Dir(dest),"relay-preserve-*.tmp");if e!=nil{return e};name:=tmp.Name();defer os.Remove(name)
  _,e=tmp.Write(raw);if e==nil{e=tmp.Sync()};ce:=tmp.Close();if e!=nil{return e};if ce!=nil{return ce}
  // Windows os.Link fails rather than overwriting if a destination already exists.
  if e=os.Link(name,dest);e!=nil{if exists(dest){return nil};return e}
  log("Archivio Connect precedente preservato")
  return nil
 }
 return nil
}
func swap(candidate string) error {
 if e:=preserveConnectData();e!=nil{return e}
	old := filepath.Join(root, "Previous-"+strconv.FormatInt(time.Now().UnixNano(), 10))
	had := exists(app)
	if had {
		if e := renameWithRetry(app, old); e != nil {
			return e
		}
	}
	if e := renameWithRetry(candidate, app); e != nil {
		if had {
			if r := renameWithRetry(old, app); r != nil {
				return fmt.Errorf("Ripristino manuale da %s: %v", old, r)
			}
		}
		return e
	}
	if had {
		if exists(previous){saved:=filepath.Join(root,"Previous-retained-"+strconv.FormatInt(time.Now().UnixNano(),10));if e:=renameWithRetry(previous,saved);e!=nil{log("Backup conservato in "+old);return nil};if e:=renameWithRetry(old,previous);e!=nil{log("Backup conservato in "+old);if r:=renameWithRetry(saved,previous);r!=nil{log("Backup precedente conservato in "+saved)};return nil};if e:=os.RemoveAll(saved);e!=nil{log("Backup aggiuntivo conservato in "+saved)}}else if e:=renameWithRetry(old,previous);e!=nil{log("Backup conservato in "+old)}
	}
	return nil
}

// Use Windows Shell COM rather than serializing undocumented assumptions into links.
type guid struct {
	A    uint32
	B, C uint16
	D    [8]byte
}

// WScript.Shell uses the supported Windows Shell shortcut API. Use a fixed script
// and pass all paths as environment data, never as executable PowerShell text.
func shellLink(mode, path, target, icon string) (string,string,error) {
 ctx,cancel:=context.WithTimeout(context.Background(),30*time.Second)
 defer cancel()
 script:=`$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false)
$w=New-Object -ComObject WScript.Shell
if ($env:AURALITH_LINK_MODE -eq 'write') {
 $s=$w.CreateShortcut($env:AURALITH_LINK_PATH)
 $s.TargetPath=$env:AURALITH_LINK_TARGET
 $s.WorkingDirectory=[IO.Path]::GetDirectoryName($env:AURALITH_LINK_TARGET)
 $s.Description='Auralith Signature'
 $s.IconLocation=$env:AURALITH_LINK_ICON+',0'
 $s.Save()
}
if (!(Test-Path -LiteralPath $env:AURALITH_LINK_PATH -PathType Leaf)) { throw 'Shortcut missing' }
$r=$w.CreateShortcut($env:AURALITH_LINK_PATH)
@{target=$r.TargetPath;icon=$r.IconLocation}|ConvertTo-Json -Compress`
 exe:=filepath.Join(os.Getenv("SystemRoot"),"System32","WindowsPowerShell","v1.0","powershell.exe")
 cmd:=exec.CommandContext(ctx,exe,"-NoLogo","-NoProfile","-NonInteractive","-Command",script)
 cmd.SysProcAttr=&syscall.SysProcAttr{HideWindow:true,CreationFlags:0x08000000}
 cmd.Env=append(os.Environ(),"AURALITH_LINK_MODE="+mode,"AURALITH_LINK_PATH="+path,"AURALITH_LINK_TARGET="+target,"AURALITH_LINK_ICON="+icon)
 out,e:=cmd.CombinedOutput()
 if e!=nil{return "","",fmt.Errorf("Windows Shell link: %w: %s",e,strings.TrimSpace(string(out)))}
 var r struct {Target string `json:"target"`;Icon string `json:"icon"`}
 if e=json.Unmarshal(bytes.TrimSpace(out),&r);e!=nil{return "","",fmt.Errorf("Windows Shell link response: %w",e)}
 if n:=strings.LastIndex(r.Icon,",");n>=0{r.Icon=strings.TrimSpace(r.Icon[:n])}
 r.Icon=strings.Trim(r.Icon,"\"")
 return r.Target,r.Icon,nil
}
func sameLinkPath(a,b string) bool {
 if a==""||b==""{return false}
 if strings.EqualFold(filepath.Clean(a),filepath.Clean(b)){return true}
 x,ex:=os.Stat(a);y,ey:=os.Stat(b)
 return ex==nil&&ey==nil&&os.SameFile(x,y)
}
func shortcut(p,target,iconPath string) error {
 if e:=os.MkdirAll(filepath.Dir(p),0755);e!=nil{return e}
 got,icon,e:=shellLink("write",p,target,iconPath)
 if e!=nil{return e}
 if !sameLinkPath(got,target)||!sameLinkPath(icon,iconPath){return fmt.Errorf("Collegamento non verificato: target=%q, icona=%q",got,icon)}
 return nil
}
func shortcutDetails(p string)(string,string,error){return shellLink("read",p,"","")}
func notifyShortcut(path string) {
 p,_:=syscall.UTF16PtrFromString(path)
 syscall.NewLazyDLL("shell32.dll").NewProc("SHChangeNotify").Call(0x00002000,0x0005,uintptr(unsafe.Pointer(p)),0)
 runtime.KeepAlive(p)
}
func installSignatureLink(dir,target,iconPath string) error {
 fresh:=filepath.Join(dir,"Auralith Signature.lnk")
 if exists(fresh){old,_,e:=shortcutDetails(fresh);if e!=nil||!sameLinkPath(old,target){return fmt.Errorf("Collegamento omonimo non appartenente a Signature; non modificato")}}
 if e:=shortcut(fresh,target,iconPath);e!=nil{return e}
 notifyShortcut(fresh);return nil
}
func signatureShortcutIcon() (string,error) {
 raw,e:=os.ReadFile(filepath.Join(app,"installed-version.txt"))
 if e!=nil{return "",e}
 v:=strings.TrimSpace(string(raw))
 if _,e=version(v);e!=nil{return "",e}
 source:=filepath.Join(app,"ui","auralith.ico")
 iconDir:=filepath.Join(root,"Icons")
 if e=os.MkdirAll(iconDir,0755);e!=nil{return "",e}
 // Versioned path avoids the Windows icon cache retaining the old executable icon.
 build,e:=os.ReadFile(filepath.Join(app,"installed-build.txt"));if e!=nil{return "",e};id:=strings.TrimSpace(string(build));if !regexp.MustCompile("^[0-9a-f]{40}$").MatchString(id){return "",fmt.Errorf("Build ID non valido")};iconPath:=filepath.Join(iconDir,"Auralith-Signature-"+v+"-"+id[:12]+".ico")
 tmp:=iconPath+".new"
 if e=copyFile(source,tmp);e!=nil{return "",e}
 if e=replaceFile(tmp,iconPath);e!=nil{os.Remove(tmp);return "",e}
 return iconPath,nil
}
func knownFolder(id guid, fallback string) string {
	var p *uint16
	h, _, _ := syscall.NewLazyDLL("shell32.dll").NewProc("SHGetKnownFolderPath").Call(uintptr(unsafe.Pointer(&id)), 0, 0, uintptr(unsafe.Pointer(&p)))
	if int32(h) < 0 || p == nil {
		return fallback
	}
	defer syscall.NewLazyDLL("ole32.dll").NewProc("CoTaskMemFree").Call(uintptr(unsafe.Pointer(p)))
	var a []uint16
	for i := 0; i < 32768; i++ {
		v := *(*uint16)(unsafe.Pointer(uintptr(unsafe.Pointer(p)) + uintptr(i*2)))
		if v == 0 {
			break
		}
		a = append(a, v)
	}
	return syscall.UTF16ToString(a)
}
func startApp() error {
	p := filepath.Join(app, "AuralithSignaturePreview.exe")
	if !exists(p) {
		return fmt.Errorf("Eseguibile non trovato")
	}
	iconPath, e := signatureShortcutIcon()
	if e != nil { return fmt.Errorf("Icona Auralith: %w", e) }
	for _, d := range []string{filepath.Join(os.Getenv("APPDATA"), "Microsoft", "Windows", "Start Menu", "Programs"), knownFolder(guid{0xb4bfcc3a, 0xdb2c, 0x424c, [8]byte{0xb0, 0x29, 0x7f, 0xe9, 0x9a, 0x87, 0xc6, 0x41}}, filepath.Join(os.Getenv("USERPROFILE"), "Desktop"))} {
		if exists(d) {
			if e := installSignatureLink(d, p, iconPath); e != nil {
				log("Collegamento: " + e.Error())
				dialog("Impossibile creare il collegamento: "+e.Error()+"\nAvvio manuale: "+p, 0x30)
			}
		}
	}
	cmd := exec.Command(p)
	cmd.Dir = app
	return cmd.Start()
}
func validateSignature(folder string)(string,error){
 marker,e:=os.ReadFile(filepath.Join(folder,"installed-edition.txt"));if e!=nil||strings.TrimSpace(string(marker))!="signature-preview"{return "",fmt.Errorf("Pacchetto di un'altra edizione")}
 v,e:=os.ReadFile(filepath.Join(folder,"installed-version.txt"));if e!=nil{return "",e};declared:=strings.TrimSpace(string(v));if _,e=version(declared);e!=nil{return "",e}
 build,e:=os.ReadFile(filepath.Join(folder,"installed-build.txt"));if e!=nil||!regexp.MustCompile("^[0-9a-f]{40}$").MatchString(strings.TrimSpace(string(build))){return "",fmt.Errorf("Build ID assente o non valido")}
 for _,p:=range []string{"AuralithSignaturePreview.exe","AuralithSignaturePreview.dll","ui/index.html","ui/auralith.ico","engine/OpenTune/OpenTune.exe"}{st,e:=os.Stat(filepath.Join(folder,filepath.FromSlash(p)));if e!=nil||!st.Mode().IsRegular()||st.Size()==0{return "",fmt.Errorf("Build incompleta: %s",p)}}
 for _,p:=range []string{"AuralithFull.exe","AuralithLite.exe","Auralith.csproj"}{if exists(filepath.Join(folder,p)){return "",fmt.Errorf("Pacchetto con identita estranea")}}
 return declared,nil
}
func run(mode,value,current string,pid int) error {
 if mode!="Install"&&mode!="Rollback"{return fmt.Errorf("Solo installazione incorporata o rollback locale; aggiornamenti online non ancora abilitati")}
 if e:=waitPID(pid);e!=nil{return e};if e:=ensureClosed();e!=nil{return e}
 stage,e:=os.MkdirTemp(root,"Stage-");if e!=nil{return e};preserveStage:=false;defer func(){if !preserveStage{os.RemoveAll(stage)}}()
 candidate:=filepath.Join(stage,"Build")
 if mode=="Rollback"{
  if _,e=validateSignature(previous);e!=nil{return fmt.Errorf("Rollback non disponibile: %w",e)}
  if _,e=validateSignature(app);e!=nil{return fmt.Errorf("Installazione attuale non valida: %w",e)}
  if e=os.Rename(previous,candidate);e!=nil{return e}
  if e=swap(candidate);e!=nil{if exists(candidate){if restore:=os.Rename(candidate,previous);restore!=nil{preserveStage=true;log("Backup manuale: "+candidate);return fmt.Errorf("Rollback fallito: %v; recupero: %v",e,restore)}};return e}
  log("Rollback Signature completato");return startApp()
 }
 proj,e:=unpack(embedded,candidate);if e!=nil{return e};if proj!=""{return fmt.Errorf("Pacchetto sorgente non consentito")}
 declared,e:=validateSignature(candidate);if e!=nil{return e}
 if exists(app){prior,e:=validateSignature(app);if e!=nil{return fmt.Errorf("Installazione esistente non riconosciuta: %w",e)};if newer(prior,declared){return fmt.Errorf("Downgrade non consentito; usa rollback")}}
 if e=ensureClosed();e!=nil{return e}
 self,e:=os.Executable();if e!=nil{return e};stable:=filepath.Join(root,"AuralithSignaturePreviewSetup.exe")
 if !sameLinkPath(self,stable){tmp:=stable+".new";if e=copyFile(self,tmp);e!=nil{return e};if e=replaceFile(tmp,stable);e!=nil{os.Remove(tmp);return e}}
 if e=swap(candidate);e!=nil{if !exists(app)&&exists(candidate){preserveStage=true;log("Build verificata conservata in "+candidate)};return e}
 if _,e=validateSignature(app);e!=nil{return e};log("Signature "+declared+" installata. Data non modificata.");return startApp()
}
func progress(done chan struct{}) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()
	u := syscall.NewLazyDLL("user32.dll")
	create := u.NewProc("CreateWindowExW")
	cls, _ := syscall.UTF16PtrFromString("STATIC")
	title, _ := syscall.UTF16PtrFromString("Auralith Signature Setup  |  Installazione in corso")
	h, _, _ := create.Call(0, uintptr(unsafe.Pointer(cls)), uintptr(unsafe.Pointer(title)), 0x10c00000, 0x80000000, 0x80000000, 490, 190, 0, 0, 0, 0)
	if h == 0 {
		return
	}
	msg, _ := syscall.UTF16PtrFromString("Preparazione di Auralith...\r\n\r\nLa preparazione puo richiedere alcuni minuti.\r\nLe impostazioni personali saranno conservate.")
	create.Call(0, uintptr(unsafe.Pointer(cls)), uintptr(unsafe.Pointer(msg)), 0x50000000, 24, 24, 440, 110, h, 0, 0, 0)
	var m [64]byte
	for {
		select {
		case <-done:
			u.NewProc("DestroyWindow").Call(h)
			return
		default:
		}
		for {
			r, _, _ := u.NewProc("PeekMessageW").Call(uintptr(unsafe.Pointer(&m)), 0, 0, 0, 1)
			if r == 0 {
				break
			}
			u.NewProc("TranslateMessage").Call(uintptr(unsafe.Pointer(&m)))
			u.NewProc("DispatchMessageW").Call(uintptr(unsafe.Pointer(&m)))
		}
		time.Sleep(30 * time.Millisecond)
	}
}
func main() {
	mode := flag.String("mode", "Install", "")
	value := flag.String("value", "", "")
	pid := flag.Int("pid", 0, "")
	current := flag.String("current", "0.0.1", "")
	flag.Parse()
	if *mode=="Install"&&dialog("Installare Auralith Signature Preview separatamente da Auralith stabile e Lite? I dati personali non verranno copiati o sostituiti.",0x24)!=6{return}
	base := os.Getenv("LOCALAPPDATA")
	if base == "" {
		dialog("Profilo Windows non disponibile", 0x10)
		return
	}
	root = filepath.Join(base, "AuralithSignaturePreview")
	app = filepath.Join(root, "App")
	previous = filepath.Join(root, "Previous")
	if e := os.MkdirAll(root, 0755); e != nil {
		dialog(e.Error(), 0x10)
		return
	}
	if e := os.Chdir(root); e != nil { dialog(e.Error(),0x10); return }
	lock, e := os.OpenFile(filepath.Join(root, "setup.lock"), os.O_CREATE|os.O_EXCL|os.O_WRONLY, 0600)
	if e != nil {
		dialog("Un installer e gia attivo. Se si e interrotto, verifica setup.lock in "+root, 0x10)
		return
	}
	lock.Close()
	defer os.Remove(filepath.Join(root, "setup.lock"))
	logFile, e = os.OpenFile(filepath.Join(root, "update.log"), os.O_APPEND|os.O_CREATE|os.O_WRONLY, 0600)
	if e != nil {
		dialog(e.Error(), 0x10)
		return
	}
	defer logFile.Close()
	done := make(chan struct{})
	go progress(done)
	e = run(*mode, *value, *current, *pid)
	close(done)
	if e != nil {
		log("ERRORE: " + e.Error())
		dialog(e.Error()+"\nLog: "+filepath.Join(root, "update.log"), 0x10)
	}
}
