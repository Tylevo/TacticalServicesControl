// Run with Node and sharp 0.35. These masks belong to the phone only.
// Keep strokes legible on the wrist. Dark cuts in the silhouette become holes.
const sharp = require("sharp"), path = require("path");
const out = path.resolve(__dirname, "../../art-inputs/UplinkUI");
require("fs").mkdirSync(out, { recursive: true });
const shape = (d, color="white") => '<path d="'+d+'" fill="'+color+'"/>';
const line = (d,w=4,color="white") => '<path d="'+d+'" stroke="'+color+'" fill="none" stroke-width="'+w+'"/>';
const ring = (x,y,r,w=4) => '<circle cx="'+x+'" cy="'+y+'" r="'+r+'" fill="none" stroke="white" stroke-width="'+w+'"/>';
const moved = (a,s) => '<g transform="'+a+'">'+s+'</g>';
const cut= d=>shape(d,'black');
const plane = shape("M63 8Q69 10 69 30L70 46 114 53V64L70 63 68 93 86 98V106L66 104 63 113 60 104 40 106V98L58 93 56 63 12 64V53L56 46 57 30Q57 10 63 8Z M34 68H46V84H34ZM80 68H92V84H80Z");
const icons={
 // type.cjs builds the TerraGroup and Inter TSC mark alongside the lettering.
 up:line("M64 118V11M22 53L64 11 106 53",9),
 extraction:line("M64 13V43M47 43H81M47 43V55L64 68L81 55V43M64 68V79C89 79 87 110 64 110C48 110 44 98 44 89",7)+shape("M32 88L49 76V99Z M51 16H77V27H51Z")+line("M14 67L26 55 38 67M90 67L102 55 114 67M26 55V92M102 55V92",6),
 priority_exfil:line("M64 8V26L23 54V106H105V54L64 26M21 54H107M38 54V106M90 54V106",7)+shape("M52 67H76V76H52Z"),
 helicopter_escort:line("M19 30L64 14 109 30V56Q109 89 64 112Q19 89 19 56Z",7)+shape("M64 35L90 54V65L64 47 38 65V54ZM64 57L90 76V87L64 69 38 87V76Z"),
 fulton:line("M55 68Q34 47 34 36A30 27 0 0 1 94 36Q94 47 73 68ZM64 70V93M45 93H83V111H45Z",6.7)+line("M64 11C50 23 48 42 64 67C79 42 78 22 64 11M36 40H92",4),
 a10_strafe:moved("rotate(38 64 64)",plane),
 double_pass:moved("translate(0,-4) scale(.79) rotate(37 64 64)",plane)+moved("translate(45,46) scale(.7) rotate(37 64 64)",plane),
 mortar_strike:line("M14 98Q43 -19 95 63M73 57L100 72 102 43",7)+line("M14 109H114M56 107L46 86 69 92 80 72 90 92 113 86 102 107",6),
 uav_recon:shape("M60 11H68L72 36 116 49V59L71 54 69 76 82 68 86 75 65 92H63L42 75 46 68 59 76 57 54 12 59V49L56 36Z")+line("M25 78 Q64 131 103 78 M10 88Q64 151 118 88",6),
 focused_sweep:line("M14 45V14H45M83 14H114V45M114 83V114H83M45 114H14V83",7)+ring(64,64,28,6)+ring(64,64,7,9),
 success:line("M18 65L49 96L112 32",11),
 warning:line("M64 12L120 110H8Z",7)+shape("M59 48H69L68 79H60ZM59 88H69V98H59Z"),
 lock:line("M39 57V42A25 25 0 0 1 89 42V57M23 55H105V112H23Z",8)+shape("M59 73H69V94H59Z"),
 next:line("M10 64H114M72 22L114 64 72 106",8),
 back:line("M118 64H14M56 22L14 64 56 106",8),
 wallet:line("M14 36L97 13V34M14 34H112V106H14ZM111 58H80V82H111",7),
 stock:line("M16 41L64 16 112 41 64 66Z M16 41V88L64 113 112 88V41M64 66V113M42 27L89 52V75",7),
 chevron:line("M42 19L87 64 42 109",11),
 tick:shape("M8 62H120V66H8ZM62 8H66V120H62Z")
};
async function mask(name,buf,w,h){
 const pixels=Buffer.alloc(w*h*4,255);
 for(let i=0;i<w*h;i++)pixels[4*i+3]=buf[i];
 await sharp(pixels,{raw:{width:w,height:h,channels:4}}).png({compressionLevel:9}).toFile(path.join(out,name+'.png'));
}
function dial(cx,cy,rad,span=360,offset=0,step=3,col='#2a3235',len=10,width=1){return Array.from({length:Math.floor(span/step)+1},(_,i)=>'<path transform="rotate('+(i*step+offset)+' '+cx+' '+cy+')" d="M'+(cx+rad)+' '+cy+'h'+(i%5?len*.42:len)+'" stroke-width="'+width+'" stroke="'+col+'"/>').join('')}
function dotgrid(color,sz=7,r=.85){return '<defs><pattern id="dot" width="'+sz+'" height="'+sz+'" patternUnits="userSpaceOnUse"><circle cx="2" cy="2" r="'+r+'" fill="'+color+'"/></pattern></defs>'}
function instrumentRing(cx,cy,r,col,w=1){return '<circle cx="'+cx+'" cy="'+cy+'" r="'+r+'" fill="none" stroke="'+col+'" stroke-width="'+w+'"/>'}

async function plate(name,w,h,content){
 const svg='<svg xmlns="http://www.w3.org/2000/svg" width="'+w+'" height="'+h+'" viewBox="0 0 '+w+' '+h+'">'+content+'</svg>';
 await sharp(Buffer.from(svg)).png({compressionLevel:9}).toFile(path.join(out,name+'.png'));
}
async function run(){
 // The dial and the registration marks are static. Labels, input, selection and the vehicle stay live.
 const shadow='<defs><radialGradient id="shadow"><stop stop-color="#020405" stop-opacity=".32"/><stop offset="1" stop-color="#020405" stop-opacity="0"/></radialGradient></defs>';
 // Dial colors are baked once for each backdrop. The live text and selection
 // use UplinkColors. Each gradient ends at the screen background color.
 // Keep the center of the dial close to its midtone so the in-raid LCD
 // doesn't wash out the vehicle. The first stop only reaches the left pane.
 const dials=[
  ["graphite","#41474C","#303539","#17191D","#0D0F11","#52585E","#8B959D"],
  ["steel_blue","#334657","#253747","#101B26","#091017","#465D70","#7797AE"],
  ["field_green","#394A40","#2B3A32","#131C18","#0B100E","#4B6052","#7D9784"],
  ["signal_red","#423B43","#342D34","#1C171D","#0F0E11","#574C56","#987B87"],
  ["slate","#323F45","#253138","#10181c","#0B0F12","#475758","#687c7f"]
 ];
 for(const [key,high,mid,low,background,grid,mark] of dials){
  const dark='<defs><radialGradient id="sky" cx="27%" cy="54%" r="59%"><stop stop-color="'+high+'"/><stop offset=".44" stop-color="'+mid+'"/><stop offset=".76" stop-color="'+low+'"/><stop offset="1" stop-color="'+background+'"/></radialGradient></defs><rect width="1024" height="576" fill="url(#sky)"/>';
  await plate(key,1024,576,dark+shadow+'<svg width="1024" height="398" y="84">'+dotgrid(grid,19,1)+'<path d="M0 0H501L433 398H0Z" fill="url(#dot)" opacity=".6"/>'+instrumentRing(272,211,324,grid)+dial(272,211,303,72,-36,1.5,mark,16,1.3)+instrumentRing(272,211,232,grid,1)+instrumentRing(272,211,173,grid,1)+'<path d="M0 211H574" stroke="'+mark+'" stroke-dasharray="4 7" opacity=".6"/>'+'</svg><ellipse cx="235" cy="398" rx="212" ry="16" fill="url(#shadow)"/>');
 }
 const light='<defs><linearGradient id="sky" x1=".28" y1="0" x2=".72" y2="1"><stop stop-color="#f5f6f6"/><stop offset="1" stop-color="#ced1d4"/></linearGradient></defs><rect width="646" height="576" fill="url(#sky)"/>';
 await plate('silver',646,576,light+shadow+dotgrid('#a9adb0',8,.85)+'<polygon points="646,118 646,459 335,459" fill="url(#dot)"/>'+instrumentRing(408,324,161,'#b8bdc0')+dial(408,324,174,360,0,3,'#989d9f',12,1.25)+'<path d="M12 325H630M408 110V540" stroke="#a2a8ab" stroke-width="1" stroke-dasharray="2 6"/>'+'<ellipse cx="289" cy="436" rx="243" ry="15" fill="url(#shadow)"/>');
 // The two white masks are tinted by the current phone palette.
 await plate('selection',512,96,'<path d="M28 0H512V96H0Z" fill="white"/>');
 await plate('edge',512,96,'<path d="M28 0H33L5 96H0Z" fill="white"/>');
 for(const [name,svg] of Object.entries(icons)){
  let xml='<svg xmlns="http://www.w3.org/2000/svg" width="512" height="512" viewBox="0 0 128 128"><rect width="128" height="128" fill="black"/>'+svg+'</svg>';
  const height=256;
  const buf=await sharp(Buffer.from(xml)).resize(256,height,{fit:'fill'}).greyscale().raw().toBuffer();
  await mask(name,buf,256,height);
 }
}
run().catch(e=>{console.error(e);process.exitCode=1;});
