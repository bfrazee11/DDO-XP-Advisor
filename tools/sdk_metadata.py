import struct as s
import sys
b=open(sys.argv[2] if len(sys.argv)>2 else 'VoK.Sdk.dll','rb').read()
u2=lambda o:s.unpack_from('<H',b,o)[0]
u4=lambda o:s.unpack_from('<I',b,o)[0]
p=u4(60); n=u2(p+6); opt=p+24; sec=opt+u2(p+20)
def off(r):
 for i in range(n):
  q=sec+i*40; v=u4(q+12)
  if v<=r<v+max(u4(q+8),u4(q+16)):return u4(q+20)+r-v
cli=off(u4(opt+(112 if u2(opt)==0x20b else 96)+14*8)); m=off(u4(cli+8))
q=m+16+((u4(m+12)+3)&~3); count=u2(q+2); q+=4; streams={}
for i in range(count):
 a,z=u4(q),u4(q+4); end=b.index(0,q+8); name=b[q+8:end].decode(); streams[name]=m+a; q=(end+4)&~3
t=streams.get('#~',streams.get('#-')); h=b[t+6]; valid=s.unpack_from('<Q',b,t+8)[0]; q=t+24; rows={}
for i in range(64):
 if valid>>i&1:rows[i]=u4(q);q+=4
S=4 if h&1 else 2; G=4 if h&2 else 2; B=4 if h&4 else 2
idx=lambda i:4 if rows.get(i,0)>=65536 else 2
coded=lambda bits,*ids:4 if max(rows.get(i,0) for i in ids)>=(1<<(16-bits)) else 2
schemas={0:[2,S,G,G,G],1:[coded(2,0,26,35,1),S,S],2:[4,S,S,coded(2,2,1,27),idx(4),idx(6)],3:[idx(4)],4:[2,S,B],5:[idx(6)],6:[4,2,2,S,B,idx(8)]}
def read(q,sizes):
 a=[]
 for z in sizes:a.append(int.from_bytes(b[q:q+z],'little'));q+=z
 return a
def st(i):return b[streams['#Strings']+i:b.index(0,streams['#Strings']+i)].decode(errors='replace')
tables={}
for k in range(7):
 sizes=schemas[k]; l=sum(sizes);tables[k]=[read(q+i*l,sizes) for i in range(rows.get(k,0))];q+=rows.get(k,0)*l
def blob(i):
 q=streams['#Blob']+i; x=b[q]; n=x if x<128 else ((x&63)<<8|b[q+1]) if x<192 else ((x&31)<<24|int.from_bytes(b[q+1:q+4],'big')); q+=1 if x<128 else 2 if x<192 else 4;return b[q:q+n].hex()
import re,sys
pat=re.compile(sys.argv[1],re.I)
for i,a in enumerate(tables[2]):
 name=st(a[2])+'.'+st(a[1])
 if pat.search(name):
  print(name)
  end=tables[2][i+1][5] if i+1<len(tables[2]) else len(tables[6])+1
  for x in tables[6][a[5]-1:end-1]:print(' ',st(x[3]),blob(x[4]))
