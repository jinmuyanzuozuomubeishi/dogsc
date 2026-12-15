using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DogSC.Replica {
 static class MotionBrowser {
  internal const string ModuleOrigin="https://dogsc-motion.invalid";
  const string ModuleStart="<script type=\"application/octet-stream\" id=\"dogsc-offline-modules\">";
  const string ModuleEnd="</script>";

  internal static string PackModules(Dictionary<string,string> modules){
   string json=EditDocument.Serializer().Serialize(modules);
   return ModuleStart+Convert.ToBase64String(Encoding.UTF8.GetBytes(json))+ModuleEnd;
  }
  static readonly object gate = new object();
  static BrowserWindow window;

  internal static byte[] Render(string html, double time, int width, int height,
   Dictionary<string,object> properties = null, Dictionary<string,object> edits = null, bool cssViewport = true) {
   return OnBrowser(browser=>browser.CaptureFrame(html,time,width,height,properties,edits,cssViewport));
  }

  internal static Dictionary<string,object> Measure(string html,double time,int width,int height,
   Dictionary<string,object> properties=null,Dictionary<string,object> edits=null) {
   return OnBrowser(browser=>browser.MeasureFrame(html,time,width,height,properties,edits));
  }

  static T OnBrowser<T>(Func<BrowserWindow,Task<T>> work) {
   lock (gate) {
    var browser = GetWindow();
    var completion = new TaskCompletionSource<T>();
    browser.BeginInvoke(new Action(async () => {
     try { completion.TrySetResult(await work(browser)); }
     catch (Exception ex) { completion.TrySetException(ex); }
    }));
    Timeout(completion.Task, "WebView2 timed out rendering HTML motion.");
    return completion.Task.GetAwaiter().GetResult();
   }
  }

  internal static void CloseTestWindow() {
   lock(gate) {
    var browser=window;
    if(browser==null||browser.IsDisposed)return;
    browser.Invoke(new Action(browser.Close));
    window=null;
   }
  }

  static BrowserWindow GetWindow() {
   if (window != null && !window.IsDisposed) return window;
   var started = new TaskCompletionSource<BrowserWindow>();
   var thread = new Thread(() => {
    try {
     using (var form = new BrowserWindow()) {
      form.Shown += async (s,e) => {
       try { await form.Initialize(); started.TrySetResult(form); }
       catch (Exception ex) { started.TrySetException(ex); form.Close(); }
      };
      Application.Run(form);
     }
    } catch (Exception ex) {
     started.TrySetException(ex);
    }
   });
   thread.SetApartmentState(ApartmentState.STA);
   thread.IsBackground = true;
   thread.Start();
   Timeout(started.Task, "WebView2 Runtime did not start. Check that Microsoft Edge WebView2 Runtime is installed.");
   try { window = started.Task.GetAwaiter().GetResult(); }
   catch (Exception ex) { throw new ArgumentException("WebView2 Runtime could not start: " + ex.Message); }
   return window;
  }

  static void Timeout(Task task,string message) {
   if (Task.WhenAny(task,Task.Delay(15000)).GetAwaiter().GetResult() != task)
    throw new ArgumentException(message);
  }

  sealed class BrowserWindow : Form {
   Dictionary<string,string> offlineModules=new Dictionary<string,string>(StringComparer.Ordinal);
   readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Transparent };
   readonly Stream empty = new MemoryStream(new byte[0], false);
   CoreWebView2 core;
   bool allowNavigation;
   string activePage;
   protected override bool ShowWithoutActivation { get { return true; } }
   protected override CreateParams CreateParams {
    get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000; return cp; }
   }

   internal BrowserWindow() {
    StartPosition = FormStartPosition.Manual;
    Location = new Point(-24000,-24000);
    ClientSize = new Size(800,600);
    FormBorderStyle = FormBorderStyle.None;
    ShowInTaskbar = false;
    Controls.Add(view);
   }

   internal async Task Initialize() {
    string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
     "DogSC.Windows","McpMotionRenderer");
    var options = new CoreWebView2EnvironmentOptions(
     "--disable-background-networking --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows");
    var environment = await CoreWebView2Environment.CreateAsync(null,profile,options);
    await view.EnsureCoreWebView2Async(environment);
    core = view.CoreWebView2;
    core.Settings.AreHostObjectsAllowed = false;
    core.Settings.IsWebMessageEnabled = false;
    core.Settings.IsStatusBarEnabled = false;
    core.Settings.AreDefaultScriptDialogsEnabled = false;
    core.Settings.AreDefaultContextMenusEnabled = false;
    core.Settings.AreDevToolsEnabled = false;
    core.Settings.AreBrowserAcceleratorKeysEnabled = false;
    core.Settings.IsZoomControlEnabled = false;
    core.NavigationStarting += (s,e) => {
     e.Cancel = !allowNavigation || (e.Uri != "about:blank" && !e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase));
     allowNavigation = false;
    };
    core.FrameNavigationStarting += (s,e) => e.Cancel = true;
    core.NewWindowRequested += (s,e) => e.Handled = true;
    core.PermissionRequested += (s,e) => e.State = CoreWebView2PermissionState.Deny;
    core.DownloadStarting += (s,e) => { e.Cancel = true; e.Handled = true; };
    core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
    core.WebResourceRequested += (s,e) => {
     string module;
     if(e.ResourceContext==CoreWebView2WebResourceContext.Script&&e.Request.Method=="GET"&&
      e.Request.Uri.StartsWith(ModuleOrigin+"/",StringComparison.Ordinal)&&offlineModules.TryGetValue(e.Request.Uri,out module)){
      e.Response=environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(module)),200,"OK",
       "Content-Type: text/javascript; charset=utf-8\r\nAccess-Control-Allow-Origin: *\r\nCache-Control: no-store");
      return;
     }
     if (e.Request.Uri.StartsWith("data:",StringComparison.OrdinalIgnoreCase) ||
         e.Request.Uri.StartsWith("blob:",StringComparison.OrdinalIgnoreCase) || e.Request.Uri == "about:blank") return;
     e.Response = environment.CreateWebResourceResponse(empty,403,"Forbidden","Content-Length: 0");
    };
    await core.CallDevToolsProtocolMethodAsync("Emulation.setDefaultBackgroundColorOverride",
     "{\"color\":{\"r\":0,\"g\":0,\"b\":0,\"a\":0}}");
   }

   async Task<Size> PrepareFrame(string html,double time,int width,int height,Dictionary<string,object> properties,
    Dictionary<string,object> edits, bool cssViewport) {
    var json = EditDocument.Serializer();
    if (html != activePage) await LoadPage(html);
    double ratio = width/(double)height;
    int cssWidth = cssViewport ? (int)Math.Round(1080*Math.Max(1,ratio)) : width;
    int cssHeight = cssViewport ? (int)Math.Round(1080*Math.Max(1,1/ratio)) : height;
    await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",json.Serialize(new {
      width=cssWidth,height=cssHeight,deviceScaleFactor=width/(double)cssWidth,mobile=false
    }));
    string arguments = json.Serialize(new object[] {time, properties ?? new Dictionary<string,object>(), edits ?? new Dictionary<string,object>()});
    string seek = @"(async function(t,p,edits){
      const declaration=document.getElementById('dogsc-params');
      if(declaration){
        let defaults;
        try{defaults=JSON.parse(declaration.textContent);}catch{}
        if(defaults && typeof defaults==='object' && !Array.isArray(defaults)){
          const fields=Object.entries(defaults).filter(([,value])=>['string','number','boolean'].includes(typeof value));
          p={...Object.fromEntries(fields),...p};
        }
      }
      // Frames share one page. Undo only editor-owned DOM writes before another clip uses it.
      const previous=window.__dogscElementUndo;
      if(Array.isArray(previous)) for(const undo of previous.reverse()) undo();
      const undoEdits=[], backgroundDecodes=[];
      window.__dogscElementUndo=undoEdits;
      const setAttr=(node,key,value)=>{
        const old=node.getAttribute(key);
        if(old===value) return;
        undoEdits.push(()=>{if(old===null) node.removeAttribute(key); else node.setAttribute(key,old);});
        node.setAttribute(key,value);
      };
      const setStyle=(node,key,value,priority='')=>{
        const old=node.style.getPropertyValue(key), oldPriority=node.style.getPropertyPriority(key);
        if(old===value && oldPriority===priority) return;
        undoEdits.push(()=>{if(old) node.style.setProperty(key,old,oldPriority); else node.style.removeProperty(key);});
        node.style.setProperty(key,value,priority);
      };
      for (const k of Object.keys(p)) {
        document.documentElement.style.setProperty('--'+k,String(p[k]));
        for (const node of document.querySelectorAll('[data-param]')) if(node.dataset.param===k) node.textContent=String(p[k]);
      }
      if(window.dogsc && typeof window.dogsc.params==='function') await window.dogsc.params(p);
      const bgEdit=edits.background;
      if(bgEdit){
        const bg=[document.body,...document.body.querySelectorAll(':scope > *, :scope > * > *')].find(el=>{
          const r=el.getBoundingClientRect(), cs=getComputedStyle(el);
          return r.width>=innerWidth*.95 && r.height>=innerHeight*.95 &&
            (cs.backgroundColor!=='rgba(0, 0, 0, 0)' || cs.backgroundImage!=='none');
        }) || document.body;
        if(typeof bgEdit.fill==='string' && CSS.supports('color',bgEdit.fill)){
          setStyle(bg,'background-color',bgEdit.fill,'important');
          setStyle(bg,'background-image','none','important');
        }
        if(typeof bgEdit.image==='string' && /^data:image\/(?:png|jpeg|webp|gif);base64,/.test(bgEdit.image)){
          const layer=document.createElement('div');
          layer.style.cssText='position:'+(bg===document.body?'fixed':'absolute')+';inset:0;z-index:-1;pointer-events:none';
          layer.style.background='center / cover no-repeat url('+JSON.stringify(bgEdit.image)+')';
          if(bg!==document.body && getComputedStyle(bg).position==='static') setStyle(bg,'position','relative');
          setStyle(bg,'isolation','isolate');
          for(const child of bg.children){
            const r=child.getBoundingClientRect();
            if(r.width>=innerWidth*.95 && r.height>=innerHeight*.95 &&
             (child.tagName==='CANVAS' || getComputedStyle(child).backgroundImage!=='none')) setStyle(child,'visibility','hidden');
          }
          bg.append(layer);
          undoEdits.push(()=>layer.remove());
          const image=new Image();
          image.src=bgEdit.image;
          backgroundDecodes.push(image.decode().catch(()=>{}));
        }
        if(bgEdit.hidden===true)setStyle(bg,'background','transparent','important');
      }
      const resolveElement=key=>{
        if(key.startsWith('#')) return document.getElementById(key.slice(1));
        if(key.startsWith('path:')) {
          // Mac uses zero-based element-child indexes from body; comments and text do not count.
          let node=document.body;
          for(const step of key.slice(5).split('.')) {
            const index=Number(step);
            if(!node || !Number.isSafeInteger(index) || index<0 || String(index)!==step || index>=node.children.length) return null;
            node=node.children[index];
          }
          // Named and split-text elements aren't addressed by structural keys in Mac.
          return node.id || node.dataset?.param || node.dataset?.name || node.classList.contains('dogsc-unit') ? null : node;
        }
        return [...document.querySelectorAll('[data-name],[data-param]')].find(n => key==='name:'+n.dataset.name || key==='param:'+n.dataset.param);
      };
      // Resolve against the original tree before any edit replaces its children.
      for (const [node,v] of Object.entries(edits).map(([key,value])=>[resolveElement(key),value])) {
        if (!node || !v) continue;
        if (typeof v.text==='string' && v.text!==node.textContent) {
          const children=[...node.childNodes], split=node.getAttribute('data-dogsc-split');
          undoEdits.push(()=>{
            node.replaceChildren(...children);
            if(split===null) node.removeAttribute('data-dogsc-split'); else node.setAttribute('data-dogsc-split',split);
          });
          node.textContent=v.text;
        }
        if (v.hidden===true) setStyle(node,'visibility','hidden','important');
        else if(v.hidden===false) setStyle(node,'visibility','');
        const dx=Number(v.movedBy?v.movedBy.x:v.dx)||0, dy=Number(v.movedBy?v.movedBy.y:v.dy)||0;
        if (dx || dy) setStyle(node,'translate',dx+'px '+dy+'px');
        // Individual CSS transform properties compose with the template's transform animation.
        if (Number.isFinite(v.scale) && v.scale>0 && Math.abs(v.scale-1)>.0001) setStyle(node,'scale',String(v.scale));
        if (Number.isFinite(v.rotation) && v.rotation!==0) setStyle(node,'rotate',v.rotation+'deg');
        if (Number.isFinite(v.opacity) && v.opacity!==1) setStyle(node,'opacity',String(Math.min(1,Math.max(0,v.opacity))),'important');
        const validColor=value=>typeof value==='string' && value.length>0 && CSS.supports('color',value);
        const svg=node.tagName.toLowerCase()==='svg';
        if (validColor(v.color)) setStyle(node,'color',v.color,'important');
        if (Number.isFinite(v.radius)) for(const corner of ['top-left','top-right','bottom-right','bottom-left'])
          setStyle(node,'border-'+corner+'-radius',Math.max(0,v.radius)+'px','important');
        if (Number.isFinite(v.strokeWidth) || validColor(v.strokeColor)) {
          const width=Number.isFinite(v.strokeWidth)?Math.max(0,v.strokeWidth):2;
          const color=validColor(v.strokeColor)?v.strokeColor:'currentColor';
          if (svg) {
            setStyle(node,'stroke',color,'important');
            setStyle(node,'stroke-width',String(width),'important');
          } else {
            setStyle(node,'outline-style',width>0?'solid':'none','important');
            setStyle(node,'outline-width',width+'px','important');
            setStyle(node,'outline-color',color,'important');
            setStyle(node,'outline-offset',(-width)+'px','important');
          }
        }
        if (validColor(v.fill)) {
          if (svg) setStyle(node,'fill',v.fill,'important');
          else {
            const cs=getComputedStyle(node);
            const background=cs.backgroundColor!=='rgba(0, 0, 0, 0)' || cs.backgroundImage!=='none';
            if (!background && parseFloat(cs.borderTopWidth)+parseFloat(cs.borderLeftWidth)>0) {
              for(const side of ['top','right','bottom','left']) setStyle(node,'border-'+side+'-color',v.fill,'important');
            } else setStyle(node,'background-color',v.fill,'important');
          }
        }
        const family=typeof v.fontFamily==='string' && CSS.supports('font-family',v.fontFamily);
        const weight=typeof v.fontWeight==='number' || typeof v.fontWeight==='string';
        if(family || weight) for(const target of [node,...node.querySelectorAll('*')]) {
          if(target!==node && ![...target.childNodes].some(c=>c.nodeType===3 && c.textContent.trim())) continue;
          if(family) setStyle(target,'font-family',v.fontFamily,'important');
          if(weight) setStyle(target,'font-weight',String(v.fontWeight),'important');
        }
        if (typeof v.image==='string' && /^data:image\/(?:png|jpeg|webp|gif);base64,/.test(v.image)) {
          if (node.tagName==='IMG') setAttr(node,'src',v.image);
          else {
            // The host already validated the project's raster asset and passed only its data URL.
            setStyle(node,'background-image','url('+JSON.stringify(v.image)+')','important');
            const image=new Image();
            image.src=v.image;
            backgroundDecodes.push(image.decode().catch(()=>{}));
          }
        }
      }
      for(const el of document.querySelectorAll('[data-split]')) {
        const text=el.textContent;
        if(el.dataset.dogscSplit===text) continue;
        const units=el.dataset.split==='words'?text.split(/(\s+)/):Array.from(text);
        el.replaceChildren(...units.map((segment,i)=>{
          const unit=document.createElement('span');
          unit.className='dogsc-unit';
          unit.style.setProperty('--i',i);
          unit.style.setProperty('--n',units.length);
          unit.textContent=segment;
          return unit;
        }));
        el.dataset.dogscSplit=text;
      }
      if(window.dogsc && typeof window.dogsc.seek==='function') await window.dogsc.seek(t);
      if(document.fonts) await document.fonts.ready;
      await Promise.all(backgroundDecodes);
      for(const image of document.images) if(image.src) await image.decode().catch(()=>{});
      for(const animation of document.getAnimations({subtree:true})) {
       animation.pause(); animation.currentTime=t*1000;
      }
      document.documentElement.getBoundingClientRect();
    }).apply(null," + arguments + ")";
    var evaluation=Map(await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new {
     expression=seek,awaitPromise=true,userGesture=false,returnByValue=true
    })));
    if(evaluation.ContainsKey("exceptionDetails")) throw new ArgumentException("DogSC HTML seek script failed.");
    return new Size(cssWidth,cssHeight);
   }

   internal async Task<byte[]> CaptureFrame(string html,double time,int width,int height,Dictionary<string,object> properties,
    Dictionary<string,object> edits,bool cssViewport){
    var css=await PrepareFrame(html,time,width,height,properties,edits,cssViewport);
    var json=EditDocument.Serializer();
    var pixels = Map(await core.CallDevToolsProtocolMethodAsync("Page.captureScreenshot",json.Serialize(new {
     format="png",fromSurface=true,captureBeyondViewport=true,
     clip=new { x=0,y=0,width=css.Width,height=css.Height,scale=1 }
    })));
    return Convert.FromBase64String((string)pixels["data"]);
   }

   internal async Task<Dictionary<string,object>> MeasureFrame(string html,double time,int width,int height,
    Dictionary<string,object> properties,Dictionary<string,object> edits){
    var viewport=await PrepareFrame(html,time,width,height,properties,edits,true);
    var json=EditDocument.Serializer();
    const string measure=@"(()=>{
      const body=document.body, width=innerWidth, height=innerHeight;
      const elements=[];
      const keyFor=el=>{
        if(el.id) return '#'+el.id;
        if(el.dataset?.param) return 'param:'+el.dataset.param;
        if(el.dataset?.name) return 'name:'+el.dataset.name;
        const steps=[];
        for(let n=el;n!==body;n=n.parentElement) steps.push(Array.prototype.indexOf.call(n.parentElement.children,n));
        return 'path:'+steps.reverse().join('.');
      };
      const opaque=c=>c && c!=='transparent' && c!=='rgba(0, 0, 0, 0)';
      let background=null;
      for(const el of body.querySelectorAll('*')){
        const tag=el.tagName.toLowerCase();
        if(el.closest('.dogsc-unit') || ['script','style','meta','br','template'].includes(tag) || (tag!=='svg' && el.closest('svg'))) continue;
        const box=el.getBoundingClientRect(), cs=getComputedStyle(el);
        if(cs.display==='none' || box.width<1 || box.height<1 || (box.width<=2 && box.height<=2)) continue;
        const hasImage=cs.backgroundImage!=='none';
        if(box.width>=width*.95 && box.height>=height*.95){
          if(!background && (opaque(cs.backgroundColor)||hasImage)) background=el;
          continue;
        }
        const named=el.id||el.dataset?.param||el.dataset?.name;
        const ownText=[...el.childNodes].some(c=>c.nodeType===3 && c.textContent.trim())||el.querySelector(':scope > .dogsc-unit');
        const drawing=['img','svg','canvas','video'].includes(tag);
        const border=['Top','Right','Bottom','Left'].some(side=>parseFloat(cs['border'+side+'Width'])>0 && cs['border'+side+'Style']!=='none' && opaque(cs['border'+side+'Color']));
        const painted=opaque(cs.backgroundColor)||hasImage||border||cs.boxShadow!=='none';
        if(!(named || ownText || drawing || (painted && el.children.length<=1))) continue;
        const text=ownText?el.textContent.trim().slice(0,1024):null;
        const key=keyFor(el);
        elements.push({key,name:el.dataset?.name||el.dataset?.param||el.id||text?.slice(0,18)||tag,kind:tag==='img'||hasImage?'image':text?'text':tag==='svg'?'shape':'box',
          text,x:box.x,y:box.y,w:box.width,h:box.height,hidden:cs.visibility==='hidden',
          color:text?cs.color:null,fill:tag==='svg'?cs.fill:opaque(cs.backgroundColor)?cs.backgroundColor:border?cs.borderTopColor:null,
          fontFamily:text?cs.fontFamily:null,fontWeight:text?parseInt(cs.fontWeight)||400:null});
        if(elements.length>=300) break;
      }
      const bodyStyle=getComputedStyle(body);
      const bg=opaque(bodyStyle.backgroundColor)||bodyStyle.backgroundImage!=='none'?bodyStyle:getComputedStyle(background||body);
      elements.unshift({key:'background',name:'Background',kind:'background',x:0,y:0,w:width,h:height,fill:bg.backgroundColor,text:null,color:null,hidden:false});
      return elements;
    })()";
    var result=Map(await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression=measure,returnByValue=true,userGesture=false})));
    if(result.ContainsKey("exceptionDetails"))throw new ArgumentException("Could not measure DogSC HTML elements.");
    var value= (Dictionary<string,object>)result["result"];
    return new Dictionary<string,object>{{"width",viewport.Width},{"height",viewport.Height},{"elements",value["value"]}};
   }

   static Dictionary<string,object> Map(string json) {
    return EditDocument.Serializer().Deserialize<Dictionary<string,object>>(json);
   }

   async Task LoadPage(string html) {
    string page=html;
    var modules=new Dictionary<string,string>(StringComparer.Ordinal);
    int marker=page.LastIndexOf(ModuleStart,StringComparison.Ordinal);
    if(marker>=0&&page.EndsWith(ModuleEnd,StringComparison.Ordinal)){
     int payload=marker+ModuleStart.Length;
     string encoded=page.Substring(payload,page.Length-payload-ModuleEnd.Length);
     if(encoded.Length<=ProjectMotion.MaxHtml&&Regex.IsMatch(encoded,@"\A[A-Za-z0-9+/=]+\z")){
      string json=Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
      var entries=EditDocument.Serializer().Deserialize<Dictionary<string,string>>(json);
      if(entries!=null&&entries.Count<=128)
       foreach(var entry in entries)
        if(entry.Key.StartsWith(ModuleOrigin+"/",StringComparison.Ordinal)&&entry.Value!=null)modules.Add(entry.Key,entry.Value);
      page=page.Substring(0,marker);
     }
    }
    activePage=null;
    offlineModules=modules;
    string moduleSource=modules.Count==0?"":" "+ModuleOrigin;
    string policy = "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; script-src 'unsafe-inline'"+moduleSource+
     "; style-src 'unsafe-inline'; img-src data: blob:; font-src data:; media-src data: blob:; frame-src 'none'; connect-src 'none'; worker-src 'none'; object-src 'none'; form-action 'none'; base-uri 'none'\">";
    var doctype=Regex.Match(page,@"\A\s*<!doctype\s+html\s*>",RegexOptions.IgnoreCase);
    string secured=page.Insert(doctype.Length,policy);
    var loaded = new TaskCompletionSource<bool>();
    EventHandler<CoreWebView2NavigationCompletedEventArgs> onLoad = (s,e) => loaded.TrySetResult(e.IsSuccess);
    core.NavigationCompleted += onLoad;
    try {
     allowNavigation = true;
     core.NavigateToString(secured);
     if (!await loaded.Task) throw new ArgumentException("WebView2 could not load DogSC HTML.");
     activePage=html;
    } finally { allowNavigation=false; core.NavigationCompleted-=onLoad; }
   }
  }
 }
}
