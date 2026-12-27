sealed partial class TimerWindow
{
    protected override void OnLoad(EventArgs e)
    {
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        base.OnLoad(e);
    }

    async Task CheckFractionalScale()
    {
        var zoom = web.ZoomFactor;
        var ratio = double.Parse(await web.ExecuteScriptAsync("devicePixelRatio"),System.Globalization.CultureInfo.InvariantCulture);
        try {
            Size = new Size(559,766);
            foreach (double scale in new[] {1.0,1.25,1.5,1.0}) {
                web.ZoomFactor = scale * zoom / ratio;
                await Check("void 0", $$"""
                    Math.abs(devicePixelRatio - {{scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}})<.02 &&
                    document.documentElement.clientWidth===innerWidth &&
                    document.documentElement.scrollHeight<=innerHeight+1 &&
                    Math.abs(select('#tools').getBoundingClientRect().bottom-innerHeight)<1 &&
                    getComputedStyle(document.documentElement).overflowY==='hidden'
                    """);
                if (scale==1.25) await CaptureWindow("fractional");
            }
        } finally { web.ZoomFactor = zoom; }
    }

    async Task CheckPalette()
    {
        await CheckGif();
        await Check("select('#palettes').children[4].click();select('#palettes').lastElementChild.click()", "!select('#colors').hidden && select('#canvasColor').value==='#28213e'");
        await Check("select('#accentColor').value='#f8baff';select('#accentColor').oninput()", "JSON.parse(localStorage.getItem('pomidor.settings')).palette.colors[2][1]==='#f8baff'");
        await Check("void 0","getComputedStyle(app).getPropertyValue('--fill').trim()==='#f8baff'");
        await CaptureWindow("colors");
        await Check("setNight(false)", "select('#canvasColor').value==='#f6f1ff'");
        await Check("setNight(true);openSettings(false);select('#compact').click()", "app.dataset.window==='compact' && getComputedStyle(select('#pillToggle')).backgroundColor==='rgb(248, 186, 255)' && getComputedStyle(select('#pill')).borderRadius==='0px'");
        await CaptureWindow("compact-colors");
        await Check("glassMode.value=0;glassMode.oninput()", "getComputedStyle(select('#pill')).backgroundImage==='none'");
        await Check("glassMode.value=45;glassMode.oninput()", "matchMedia('(prefers-reduced-transparency:reduce),(prefers-contrast:more)').matches || getComputedStyle(select('#pill')).backgroundImage!=='none'");
        await Check("select('#expand').click()", "app.dataset.window==='normal'");
        await Check("menu.click();select('#palettes').firstElementChild.click()", "select('#colors').hidden && !app.hasAttribute('data-palette')");
    }

    async Task CheckGif()
    {
        // Upload a looping two-frame GIF through the picker, then decode the stored file.
        await Check("void 0","!!database");
        await Check("""
            (()=>{
              const data = atob('R0lGODlhAQABAIAAAP8AAAD/ACH/C05FVFNDQVBFMi4wAwEAAAAh+QQACgAAACwAAAAAAQABAAACAkQBACH5BAAKAAAALAAAAAABAAEAAAICTAEAOw==');
              for (const input of document.querySelectorAll('#slots input,#background input')) {
                const transfer = new DataTransfer();
                transfer.items.add(new File([Uint8Array.from(data,c=>c.charCodeAt(0))],'test.gif',{type:'image/gif'}));
                input.files=transfer.files;
                input.dispatchEvent(new Event('change'));
              }
            })()
            ""","Object.keys(photos).length===4 && !select('figure img').hidden && face.classList.contains('custom')");
        await Check("""
            (()=>{
              const read = database.transaction('images').objectStore('images').getAll();
              read.onsuccess = async ()=>{
                let count = 0;
                for(const file of read.result){
                  const decoder = new ImageDecoder({data:await file.arrayBuffer(),type:file.type});
                  await decoder.tracks.ready;
                  if(decoder.tracks.selectedTrack.frameCount===2) count++;
                  decoder.close();
                }
                window.animatedFiles = count;
              };
            })()
            ""","window.animatedFiles===4");
        await Check("Object.values(slots).forEach(slot=>slot.remove.click())","!Object.keys(photos).length && !face.classList.contains('custom')");
    }

    async Task CheckDesign()
    {
        await Check("editPose('finish')", "getComputedStyle(loop).appearance==='base-select' && entry.getBoundingClientRect().top-loop.getBoundingClientRect().bottom>=10");
        await Check("setNight(false);loop.focus()", "document.activeElement===loop");
        var core = web.CoreWebView2;
        async Task Key(string name,int key) {
            foreach(var kind in new[]{"keyDown","keyUp"})
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",System.Text.Json.JsonSerializer.Serialize(new{type=kind,key=name,code=name,windowsVirtualKeyCode=key}));
        }
        await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", """{"expression":"document.querySelector('#loop').showPicker()","userGesture":true}""");
        await Check("void 0","loop.matches(':open')");
        await CaptureWindow("dropdown");
        await Key("Escape",27);
        await Check("void 0","!settings.hidden && !loop.matches(':open')");
        foreach(var effect in new[]{"heart","spark","salute"}) {
            await Check($"entry.value='{effect}';entry.oninput()", "reduced.matches || select('#party').children.length>=15");
        }
        await CaptureWindow("celebration");
        await Check("select('#audioTab').click()", "!select('#soundPanel').hidden");
        CheckAudio();
        await Check("select('[data-track=rain]').click()", "!ambientLevel.disabled && track==='rain'");
        await CaptureWindow("sound");
        await Check("select('[data-track=off]').click()", "ambientLevel.disabled");
        await Check("openSettings(false);select('#compact').click()", "app.dataset.window==='compact' && !app.classList.contains('night')");
        await web.ExecuteScriptAsync("document.activeElement.blur()");
        await CaptureWindow("compact-day");
        await Check("select('#expand').click()", "app.dataset.window==='normal'");
        await Check("setNight(true);menu.click();showStudio(true)", "!studio.hidden");
    }
}
