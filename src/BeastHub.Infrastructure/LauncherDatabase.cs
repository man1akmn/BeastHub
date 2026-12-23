using System.Runtime.InteropServices;
using System.Text;

namespace BeastHub.Infrastructure;

// Use the Windows SQLite engine in read-only mode. Only fixed queries against
// known tables are allowed. Never load an extension or execute imported SQL.
internal sealed class LauncherDatabase : IDisposable
{
    const string Lib="winsqlite3.dll";
    [DllImport(Lib)] static extern int sqlite3_open_v2(byte[] path,out nint db,int flags,nint vfs);
    [DllImport(Lib)] static extern int sqlite3_close(nint db);
    [DllImport(Lib)] static extern int sqlite3_limit(nint db,int id,int value);
    [DllImport(Lib)] static extern int sqlite3_prepare_v2(nint db,byte[] sql,int count,out nint statement,nint tail);
    [DllImport(Lib)] static extern int sqlite3_step(nint statement);
    [DllImport(Lib)] static extern int sqlite3_finalize(nint statement);
    [DllImport(Lib)] static extern int sqlite3_column_bytes(nint statement,int index);
    [DllImport(Lib)] static extern nint sqlite3_column_blob(nint statement,int index);
    nint db;
    public LauncherDatabase(string path)
    {
        if(sqlite3_open_v2(Encoding.UTF8.GetBytes(Path.GetFullPath(path)+"\0"),out db,1,0)!=0)
        {
            Dispose();
            throw new InvalidDataException();
        }
        sqlite3_limit(db,0,32*1024*1024);
        // Keep the schema check and all reads on one SQLite snapshot, including live WAL pages.
        try { _=Rows("BEGIN",0).ToArray(); }
        catch { Dispose();throw; }
    }

    public bool HasGhub=>Rows("SELECT name FROM sqlite_master WHERE type='table' AND lower(name)='data'",1).Any();

    public string Ghub()=>Rows("SELECT file FROM data ORDER BY _id DESC LIMIT 1",1).Single()[0];
    public IEnumerable<string[]> Steel()
    {
        if(!Rows("SELECT name FROM sqlite_master WHERE type='table' AND lower(name)='configurations'",1).Any())
            throw new InvalidDataException();
        return Rows("SELECT name,settings FROM configurations LIMIT 257",2);
    }

    IEnumerable<string[]> Rows(string sql,int columns)
    {
        if(sqlite3_prepare_v2(db,Encoding.UTF8.GetBytes(sql+"\0"),-1,out var query,0)!=0)
            throw new InvalidDataException();
        try
        {
            int remaining=32*1024*1024;
            int rc;
            while((rc=sqlite3_step(query))==100)
            {
                var row=new string[columns];
                for(int i=0;i<columns;i++)
                {
                    var value=sqlite3_column_blob(query,i);
                    int length=sqlite3_column_bytes(query,i);
                    if(length<0 || (remaining-=length)<0)throw new InvalidDataException();
                    row[i]=length==0?"":Marshal.PtrToStringUTF8(value,length)??"";
                }
                yield return row;
            }
            if(rc!=101)throw new InvalidDataException();
        }
        finally { sqlite3_finalize(query); }
    }

    public void Dispose(){if(db!=0)sqlite3_close(db);db=0;}
}
