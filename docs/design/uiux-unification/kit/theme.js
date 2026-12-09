// Light/dark switch for the mockups: add #dark to the URL, or use the button in the header.
(function(){
  function apply(d){document.querySelectorAll('.app').forEach(function(a){ if(!a.dataset.fixedTheme){ if(d) a.setAttribute('data-theme','dark'); else a.removeAttribute('data-theme'); }});}
  document.addEventListener('DOMContentLoaded',function(){
    document.querySelectorAll('.app[data-theme]').forEach(function(a){a.dataset.fixedTheme='1';});
    var dark=location.hash==='#dark'; apply(dark);
    var m=document.querySelector('.mock-meta'); if(!m) return;
    var b=document.createElement('button'); b.className='theme-toggle'; b.textContent=dark?'Light theme':'Dark theme';
    b.onclick=function(){dark=!dark; apply(dark); b.textContent=dark?'Light theme':'Dark theme'; history.replaceState(null,'',dark?'#dark':'#');};
    m.insertBefore(b,m.firstChild);
  });
})();
