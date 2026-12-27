function createPalette(app, save) {
  // Background, primary action and running timer. Keep custom colors per mode.
  const presets = [
    ['Помидорка',['#fff8ef','#b53d2b','#276a61'],['#20223e','#ffc09f','#b4e7d9']],
    ['Роща',['#f2f7eb','#327452','#986021'],['#142f2b','#8ad9a5','#ffcf85']],
    ['Океан',['#edf7ff','#1767ac','#007574'],['#10273e','#70caff','#63e1d1']],
    ['Угли',['#fff2e4','#af451a','#8e4560'],['#352022','#ff995c','#ffcb88']],
    ['Ирис',['#f6f1ff','#7345bc','#ac376d'],['#28213e','#c3a2ff','#ff9fc6']],
    ['Сакура',['#fff0f4','#b33164','#6653a6'],['#351e32','#ff9bbb','#c8aeff']]
  ];
  const custom = presets.length;
  const state = {index:0,colors:{}};
  const mode = () => app.classList.contains('night') ? 2 : 1;
  const fields = [...document.querySelectorAll('#colors input')];
  const row = document.querySelector('#palettes');
  const buttons = [...presets,['Своя']].map(([name],index)=>{
    const button = document.createElement('button');
    button.type = 'button';
    button.ariaLabel = name;
    button.dataset.index = index;
    button.onclick = ()=>{
      if(index===custom && state.index!==custom){
        for(const m of [1,2]) state.colors[m] ??= [...presets[state.index][m]];
      }
      state.index=index;
      render();
      save();
    };
    if(index===custom) button.innerHTML='<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 20l5-1L21 7l-4-4L5 15zM14 6l4 4"/></svg>';
    row.append(button);
    return button;
  });
  fields.forEach((field,i)=>field.oninput=()=>{
    state.colors[mode()][i]=field.value;
    render();
    save();
  });
  document.querySelector('#resetColors').onclick=()=>{
    state.colors[mode()]=[...presets[0][mode()]];
    render();
    save();
  };

  function luminance(hex){
    const rgb=hex.slice(1).match(/../g).map(x=>parseInt(x,16)/255)
      .map(x=>x<=.04045 ? x/12.92 : ((x+.055)/1.055)**2.4);
    return rgb[0]*.2126+rgb[1]*.7152+rgb[2]*.0722;
  }
  const foreground = hex => luminance(hex)>.179 ? '#000000' : '#ffffff';
  const properties = ['panel','primary','primary-text','active','active-ink','ink','accent','on-accent','focus'];
  function render(){
    const m=mode();
    buttons.forEach((button,i)=>{
      button.setAttribute('aria-pressed',String(i===state.index));
      if(i===custom) return;
      const [base,accent,active]=presets[i][m];
      button.style.setProperty('--swatch','conic-gradient(from 45deg,'+accent+' 25%,'+active+' 25% 50%,'+base+' 50%)');
    });
    document.querySelector('#paletteName').textContent=buttons[state.index].ariaLabel;
    document.querySelector('#colors').hidden=state.index!==custom;
    app.toggleAttribute('data-palette',state.index!==0);
    if(!state.index){
      properties.forEach(key=>app.style.removeProperty('--'+key));
      return;
    }
    const colors=state.index===custom ? state.colors[m] : presets[state.index][m];
    fields.forEach((field,i)=>field.value=colors[i]);
    const [base,accent,active]=colors;
    const ink=foreground(base);
    const a=luminance(accent)+.05,b=luminance(base)+.05;
    const readable=Math.max(a/b,b/a)>=4.5 ? accent : ink;
    const values=[base,accent,foreground(accent),active,foreground(active),ink,readable,foreground(readable),readable];
    properties.forEach((key,i)=>app.style.setProperty('--'+key,values[i]));
  }
  function restore(saved){
    if(!Number.isInteger(saved?.index)||saved.index<0||saved.index>custom) return;
    for(const m of [1,2]){
      const colors=saved.colors?.[m];
      if(Array.isArray(colors)&&colors.length===3&&colors.every(x=>typeof x==='string'&&/^#[a-f0-9]{6}$/i.test(x)))
        state.colors[m]=colors;
      else if(saved.index===custom) state.colors[m]=[...presets[0][m]];
    }
    state.index=saved.index;
  }
  return {state,render,restore};
}
