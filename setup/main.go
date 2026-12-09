package main

import (
	"archive/zip"
	"bytes"
	"crypto/sha256"
	"context"
	_ "embed"
	"encoding/hex"
	"encoding/json"
	"encoding/xml"
	"flag"
	"fmt"
	"io"
	"net/http"
	"net/url"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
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
	t, _ := syscall.UTF16PtrFromString("Auralith Setup")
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
	check := exec.Command("tasklist.exe", "/FI", "IMAGENAME eq AuralithFull.exe", "/FO", "CSV", "/NH")
	check.SysProcAttr = &syscall.SysProcAttr{HideWindow: true, CreationFlags: 0x08000000}
	out, e := check.Output()
	if e != nil {
		return e
	}
	if strings.Contains(strings.ToLower(string(out)), `"auralithfull.exe"`) {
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
func https(s string) (*url.URL, error) {
	u, e := url.Parse(s)
	if e != nil || u.Scheme != "https" || u.Hostname() == "" || u.User != nil {
		return nil, fmt.Errorf("URL HTTPS richiesto")
	}
	return u, nil
}
func fetch(s string, max int64) ([]byte, error) {
	u, e := https(s)
	if e != nil {
		return nil, e
	}
	c := http.Client{Timeout: 180 * time.Second, CheckRedirect: func(r *http.Request, v []*http.Request) error {
		if len(v) > 5 || r.URL.Scheme != "https" || r.URL.User != nil {
			return fmt.Errorf("Redirect non consentito")
		}
		return nil
	}}
	r, e := c.Get(u.String())
	if e != nil {
		return nil, e
	}
	defer r.Body.Close()
	if r.StatusCode != 200 {
		return nil, fmt.Errorf("HTTP %d", r.StatusCode)
	}
	b, e := io.ReadAll(io.LimitReader(r.Body, max+1))
	if int64(len(b)) > max {
		return nil, fmt.Errorf("Download troppo grande")
	}
	return b, e
}
func remote(s, current string) ([]byte, string, error) {
	var m struct{ Version, URL, SHA256, Edition string }
	b, e := fetch(s, 65536)
	if e != nil {
		return nil, "", e
	}
	if e = json.Unmarshal(b, &m); e != nil {
		return nil, "", e
	}
	if m.Edition != "full" { return nil, "", fmt.Errorf("Manifest di un'altra edizione o senza edizione") }
	if !newer(m.Version, current) {
		return nil, "", fmt.Errorf("Versione non piu recente")
	}
	u, e := https(m.URL)
	if e != nil {
		return nil, "", e
	}
	v, _ := https(s)
	if u.Hostname() != v.Hostname() && !(v.Hostname() == "raw.githubusercontent.com" && u.Hostname() == "github.com") {
		return nil, "", fmt.Errorf("Host pacchetto diverso dal canale")
	}
	h, e := hex.DecodeString(m.SHA256)
	if e != nil || len(h) != 32 {
		return nil, "", fmt.Errorf("SHA256 non valido")
	}
	if dialog("Installare la versione "+m.Version+" dal canale fidato?\n"+u.Hostname()+"\nSHA256 verifica integrita, non identita dell'autore.", 0x24) != 6 {
		return nil, "", fmt.Errorf("Operazione annullata")
	}
	b, e = fetch(m.URL, 250_000_000)
	if e != nil {
		return nil, "", e
	}
	sum := sha256.Sum256(b)
	if !bytes.Equal(h, sum[:]) {
		return nil, "", fmt.Errorf("SHA256 non corrispondente")
	}
	return b, m.Version, nil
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
func swap(candidate string) error {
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
		if e := os.RemoveAll(previous); e != nil {
			log("Backup conservato in " + old)
		} else if e = os.Rename(old, previous); e != nil {
			log("Backup conservato in " + old)
		}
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
 $s.Description='Auralith'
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
func installFullLink(dir, target, iconPath string) error {
 fresh:=filepath.Join(dir,"Auralith.lnk")
 if e:=shortcut(fresh,target,iconPath);e!=nil{return e}
 // Only remove the old Full shortcut if it belongs to this installation.
 old:=filepath.Join(dir,"Auralith Full.lnk")
 if exists(old) {
  oldTarget,_,e:=shortcutDetails(old)
  if e==nil&&sameLinkPath(oldTarget,target) {
   if e=os.Remove(old);e!=nil{return fmt.Errorf("Vecchio collegamento: %w",e)}
   notifyShortcut(old)
  } else if e!=nil {log("Vecchio collegamento non modificato: "+e.Error())}
 }
 notifyShortcut(fresh)
 return nil
}
func fullShortcutIcon() (string,error) {
 raw,e:=os.ReadFile(filepath.Join(app,"installed-version.txt"))
 if e!=nil{return "",e}
 v:=strings.TrimSpace(string(raw))
 if _,e=version(v);e!=nil{return "",e}
 source:=filepath.Join(app,"ui","auralith.ico")
 iconDir:=filepath.Join(root,"Icons")
 if e=os.MkdirAll(iconDir,0755);e!=nil{return "",e}
 // Versioned path avoids the Windows icon cache retaining the old executable icon.
 iconPath:=filepath.Join(iconDir,"Auralith-"+v+".ico")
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
	p := filepath.Join(app, "AuralithFull.exe")
	if !exists(p) {
		return fmt.Errorf("Eseguibile non trovato")
	}
	iconPath, e := fullShortcutIcon()
	if e != nil { return fmt.Errorf("Icona Auralith: %w", e) }
	for _, d := range []string{filepath.Join(os.Getenv("APPDATA"), "Microsoft", "Windows", "Start Menu", "Programs"), knownFolder(guid{0xb4bfcc3a, 0xdb2c, 0x424c, [8]byte{0xb0, 0x29, 0x7f, 0xe9, 0x9a, 0x87, 0xc6, 0x41}}, filepath.Join(os.Getenv("USERPROFILE"), "Desktop"))} {
		if exists(d) {
			if e := installFullLink(d, p, iconPath); e != nil {
				log("Collegamento: " + e.Error())
				dialog("Impossibile creare il collegamento: "+e.Error()+"\nAvvio manuale: "+p, 0x30)
			}
		}
	}
	cmd := exec.Command(p)
	cmd.Dir = app
	return cmd.Start()
}
func run(mode, value, current string, pid int) error {
	if e := waitPID(pid); e != nil {
		return e
	}
	if e := ensureClosed(); e != nil {
		return e
	}
	stage, e := os.MkdirTemp(root, "Stage-")
	if e != nil {
		return e
	}
	defer os.RemoveAll(stage)
	if mode == "Rollback" {
		marker, err := os.ReadFile(filepath.Join(previous, "installed-edition.txt"))
		if err != nil || strings.TrimSpace(string(marker)) != "full" { return fmt.Errorf("Rollback di edizione non valido") }
		if !exists(filepath.Join(previous, "AuralithFull.exe")) {
			return fmt.Errorf("Nessun rollback disponibile")
		}
		candidate := filepath.Join(stage, "Build")
		if e = os.Rename(previous, candidate); e != nil {
			return e
		}
		if e = swap(candidate); e != nil {
			if exists(candidate) {
				os.Rename(candidate, previous)
			}
			return e
		}
		log("Rollback completato")
		return startApp()
	}
	var data []byte
	var want string
	switch mode {
	case "Install":

		data = embedded
	case "Local":
		if dialog("Compilare il pacchetto locale? Usa solo sorgenti di provenienza fidata.\n"+value, 0x24) != 6 {
			return fmt.Errorf("Operazione annullata")
		}
		f, e := os.Open(value)
		if e != nil {
			return e
		}
		data, e = io.ReadAll(io.LimitReader(f, 250_000_001))
		f.Close()
		if e != nil {
			return e
		}
		if len(data) > 250_000_000 {
			return fmt.Errorf("Archivio troppo grande")
		}
	case "Remote":
		data, want, e = remote(value, current)
		if e != nil {
			return e
		}
	default:
		return fmt.Errorf("Modalita non valida")
	}
	source := filepath.Join(stage, "Source")
	proj, e := unpack(data, source)
	if e != nil {
		return e
	}
	candidate := filepath.Join(stage, "Build")
	declared := ""
	if proj == "" {
		marker, err := os.ReadFile(filepath.Join(source, "installed-edition.txt"))
		if err != nil || strings.TrimSpace(string(marker)) != "full" { return fmt.Errorf("Pacchetto di un'altra edizione o senza edizione") }
		if mode != "Install" { return fmt.Errorf("Pacchetto precompilato: usa l’installer GitHub verificato") }
		v, err := os.ReadFile(filepath.Join(source, "installed-version.txt"))
		if err != nil { return fmt.Errorf("Manifest build assente: %w", err) }
		declared = strings.TrimSpace(string(v))
		if _, e = version(declared); e != nil { return e }
		if pid > 0 && !newer(declared,current) { return fmt.Errorf("Versione non piu recente") }
		if e = os.Rename(source,candidate); e != nil { return e }
		log("Installazione build Windows precompilata "+declared)
	} else {
	raw, e := os.ReadFile(proj)
	if e != nil {
		return e
	}
	var doc struct {
		Groups []struct {
			Version string `xml:"Version"`
			AssemblyName string `xml:"AssemblyName"`
		} `xml:"PropertyGroup"`
	}
	if e = xml.Unmarshal(raw, &doc); e != nil {
		return e
	}
	validEdition := false
	for _, g := range doc.Groups { if g.AssemblyName == "AuralithFull" { validEdition = true } }
	if !validEdition { return fmt.Errorf("Progetto di un'altra edizione") }
	for _, g := range doc.Groups {
		if g.Version != "" {
			declared = g.Version
			break
		}
	}
	if _, e = version(declared); e != nil {
		return e
	}
	if want != "" && declared != want {
		return fmt.Errorf("Versione progetto diversa dal manifest")
	}
	dotnet, e := exec.LookPath("dotnet.exe")
	if e != nil {
		return fmt.Errorf(".NET 8 SDK non trovato. Installalo tramite il canale autorizzato IT")
	}
	log("Compilazione Auralith " + declared + " (la versione attuale resta intatta)")
	cmd := exec.Command(dotnet, "publish", proj, "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-o", candidate, "--nologo")
	cmd.Dir = filepath.Dir(proj)
	cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true, CreationFlags: 0x08000000}
	out := io.Writer(logFile)
	cmd.Stdout = out
	cmd.Stderr = out
	if e = cmd.Run(); e != nil {
		return fmt.Errorf("Compilazione non riuscita: %w", e)
	}
	}
	if !exists(filepath.Join(candidate, "AuralithFull.exe")) || !exists(filepath.Join(candidate, "ui", "index.html")) {
		return fmt.Errorf("Build incompleta")
	}
	// Record and verify the actual published assembly version before replacing files.
	if !exists(filepath.Join(candidate, "AuralithFull.dll")) {
		return fmt.Errorf("Assembly mancante")
	}
	if e = os.WriteFile(filepath.Join(candidate, "installed-edition.txt"), []byte("full"), 0644); e != nil { return e }
	// The generated version file is derived from the project, never from UI constants.
	if e = os.WriteFile(filepath.Join(candidate, "installed-version.txt"), []byte(declared), 0644); e != nil {
		return e
	}
	if e = ensureClosed(); e != nil {
		return e
	}
	self, _ := os.Executable()
	stable := filepath.Join(root, "AuralithFullSetup.exe")
	if !strings.EqualFold(self, stable) {
		tmp := stable + ".new"
		if e = copyFile(self, tmp); e != nil {
			return e
		}
		if e = replaceFile(tmp, stable); e != nil {
			os.Remove(tmp)
			return e
		}
	}
	if e = swap(candidate); e != nil {
		return e
	}
	installed, e := os.ReadFile(filepath.Join(app, "installed-version.txt"))
	if e != nil || string(installed) != declared {
		return fmt.Errorf("Verifica versione installata fallita")
	}
	log("Installata " + declared + ". Dati personali conservati. Percorso: " + filepath.Join(app, "AuralithFull.exe"))
	return startApp()
}
func progress(done chan struct{}) {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()
	u := syscall.NewLazyDLL("user32.dll")
	create := u.NewProc("CreateWindowExW")
	cls, _ := syscall.UTF16PtrFromString("STATIC")
	title, _ := syscall.UTF16PtrFromString("Auralith Setup  |  Installazione in corso")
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
	base := os.Getenv("LOCALAPPDATA")
	if base == "" {
		dialog("Profilo Windows non disponibile", 0x10)
		return
	}
	root = filepath.Join(base, "AuralithFull")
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
