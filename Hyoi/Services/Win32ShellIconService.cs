using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Hyoi.Services
{
  /// <summary>
  /// Windows シェルからファイル/フォルダのアイコンまたはサムネイルを取得する実装。
  ///
  /// 取得優先順位：
  /// 1. IShellItemImageFactory::GetImage（256×256） … 画像はサムネイル、それ以外は高解像度アイコン
  /// 2. SHGetImageList(SHIL_JUMBO, 256×256)        … システムイメージリスト経由
  /// 3. SHGetFileInfo(SHGFI_LARGEICON, 32×32)      … 旧 API フォールバック
  /// </summary>
  [SupportedOSPlatform("windows")]
  public sealed class Win32ShellIconService : IShellIconService
  {
    private const int PreferredSize = 256;

    public Bitmap? GetIcon(string path)
    {
      if (string.IsNullOrEmpty(path))
        return null;

      // 第一候補：実ファイルが存在するなら IShellItemImageFactory（サムネイル対応）
      var bmp = GetImageViaShellItem(path, PreferredSize);
      if (bmp is not null)
        return bmp;

      // 第二候補：システムイメージリストの SHIL_JUMBO（256×256）
      bmp = GetIconFromImageList(path, SHIL_JUMBO);
      if (bmp is not null)
        return bmp;

      // 第三候補：従来の SHGFI_LARGEICON（32×32）
      return GetIconLegacy(path);
    }

    // ---- 第一候補：IShellItemImageFactory ----

    /// <summary>
    /// 画像ファイルならサムネイル、それ以外なら高解像度アイコンを返す。
    /// 実ファイルが存在しない場合は null を返す。
    /// </summary>
    private static Bitmap? GetImageViaShellItem(string path, int size)
    {
      // 実ファイルが無い場合は IShellItem 自体作れないので諦める
      if (!File.Exists(path) && !Directory.Exists(path))
        return null;

      var iidShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"); // IID_IShellItem
      var hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iidShellItem, out var unknown);
      if (hr != 0 || unknown == IntPtr.Zero)
        return null;

      IShellItemImageFactory? factory = null;
      try
      {
        // IUnknown → IShellItemImageFactory にキャスト
        // （SHCreateItemFromParsingName は IShellItem を返すが、
        //  IShellItemImageFactory も同じオブジェクトが実装している）
        factory = Marshal.GetObjectForIUnknown(unknown) as IShellItemImageFactory;
      }
      finally
      {
        Marshal.Release(unknown);
      }
      if (factory is null)
        return null;

      try
      {
        var sz = new SIZE { cx = size, cy = size };
        // SIIGBF_BIGGERSIZEOK : 指定サイズより大きいネイティブビットマップでも OK
        // SIIGBF_RESIZETOFIT  : 必要に応じてリサイズして返す
        var hr2 = factory.GetImage(sz, SIIGBF_BIGGERSIZEOK | SIIGBF_RESIZETOFIT, out var hbitmap);
        if (hr2 != 0 || hbitmap == IntPtr.Zero)
          return null;

        try
        {
          return ConvertHBitmapToBitmap(hbitmap);
        }
        finally
        {
          DeleteObject(hbitmap);
        }
      }
      finally
      {
        Marshal.ReleaseComObject(factory);
      }
    }

    // ---- 第二候補：SHGetImageList(SHIL_JUMBO) ----

    private static Bitmap? GetIconFromImageList(string path, int imageListSize)
    {
      var shfi = new SHFILEINFO();
      const uint flags = SHGFI_SYSICONINDEX | SHGFI_USEFILEATTRIBUTES;

      var himl = SHGetFileInfo(
          path,
          FILE_ATTRIBUTE_NORMAL,
          ref shfi,
          (uint)Marshal.SizeOf<SHFILEINFO>(),
          flags);

      if (himl == IntPtr.Zero)
        return null;

      var iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"); // IID_IImageList
      var hr = SHGetImageList(imageListSize, ref iid, out var imageList);
      if (hr != 0 || imageList is null)
        return null;

      try
      {
        var hr2 = imageList.GetIcon(shfi.iIcon, ILD_TRANSPARENT, out var hIcon);
        if (hr2 != 0 || hIcon == IntPtr.Zero)
          return null;

        try
        {
          return ConvertHIconToBitmap(hIcon);
        }
        finally
        {
          DestroyIcon(hIcon);
        }
      }
      finally
      {
        Marshal.ReleaseComObject(imageList);
      }
    }

    // ---- 第三候補：SHGFI_LARGEICON ----

    private static Bitmap? GetIconLegacy(string path)
    {
      var shfi = new SHFILEINFO();
      const uint flags = SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES;

      var result = SHGetFileInfo(
          path,
          FILE_ATTRIBUTE_NORMAL,
          ref shfi,
          (uint)Marshal.SizeOf<SHFILEINFO>(),
          flags);

      if (result == IntPtr.Zero || shfi.hIcon == IntPtr.Zero)
        return null;

      try
      {
        return ConvertHIconToBitmap(shfi.hIcon);
      }
      finally
      {
        DestroyIcon(shfi.hIcon);
      }
    }

    // ---- 変換ヘルパー ----

    /// <summary>
    /// HICON → Avalonia.Bitmap （アイコン由来。アルファ問題は GDI+ 経由でも実害が少ない）
    /// </summary>
    private static Bitmap ConvertHIconToBitmap(IntPtr hIcon)
    {
      using var icon = System.Drawing.Icon.FromHandle(hIcon);
      using var bmp = icon.ToBitmap();
      using var ms = new MemoryStream();
      bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
      ms.Position = 0;
      return new Bitmap(ms);
    }

    /// <summary>
    /// HBITMAP → Avalonia.Bitmap （サムネイル由来。GetDIBits でアルファを保持して取得）
    ///
    /// IShellItemImageFactory が返す HBITMAP は 32bpp プレマルチプライ BGRA だが、
    /// System.Drawing.Image.FromHbitmap だとアルファが落ちる古典的な罠があるため、
    /// GDI の GetDIBits で生のピクセルを直接読む。
    /// </summary>
    private static Bitmap? ConvertHBitmapToBitmap(IntPtr hbitmap)
    {
      var info = new BITMAP();
      if (GetObject(hbitmap, Marshal.SizeOf<BITMAP>(), ref info) == 0)
        return null;

      var width = info.bmWidth;
      var height = info.bmHeight;
      if (width <= 0 || height <= 0)
        return null;

      // BITMAPINFOHEADER：32bpp、トップダウン（biHeight に負値）
      var bmi = new BITMAPINFO
      {
        bmiHeader = new BITMAPINFOHEADER
        {
          biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
          biWidth = width,
          biHeight = -height,
          biPlanes = 1,
          biBitCount = 32,
          biCompression = 0, // BI_RGB
        }
      };

      var stride = width * 4;
      var pixels = new byte[stride * height];

      var hdc = GetDC(IntPtr.Zero);
      try
      {
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
          var lines = GetDIBits(
              hdc, hbitmap, 0u, (uint)height,
              handle.AddrOfPinnedObject(),
              ref bmi, 0u);
          if (lines == 0)
            return null;
        }
        finally
        {
          handle.Free();
        }
      }
      finally
      {
        ReleaseDC(IntPtr.Zero, hdc);
      }

      var bitmap = new WriteableBitmap(
          new PixelSize(width, height),
          new Vector(96, 96),
          PixelFormat.Bgra8888,
          AlphaFormat.Premul);

      using var fb = bitmap.Lock();
      Marshal.Copy(pixels, 0, fb.Address, pixels.Length);
      return bitmap;
    }

    // ============ P/Invoke 定義 ============

    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint SHGFI_SYSICONINDEX = 0x000004000;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

    private const int SHIL_JUMBO = 0x4; // 256×256

    private const uint ILD_TRANSPARENT = 0x00000001;

    // IShellItemImageFactory::GetImage flags
    private const uint SIIGBF_RESIZETOFIT = 0x00000000;
    private const uint SIIGBF_BIGGERSIZEOK = 0x00000001;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
      public IntPtr hIcon;
      public int iIcon;
      public uint dwAttributes;
      [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
      public string szDisplayName;
      [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
      public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
      public int cx;
      public int cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
      public int bmType;
      public int bmWidth;
      public int bmHeight;
      public int bmWidthBytes;
      public ushort bmPlanes;
      public ushort bmBitsPixel;
      public IntPtr bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
      public uint biSize;
      public int biWidth;
      public int biHeight;
      public ushort biPlanes;
      public ushort biBitCount;
      public uint biCompression;
      public uint biSizeImage;
      public int biXPelsPerMeter;
      public int biYPelsPerMeter;
      public uint biClrUsed;
      public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
      public BITMAPINFOHEADER bmiHeader;
      [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
      public uint[] bmiColors;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHGetFileInfoW")]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        ref SHFILEINFO psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("shell32.dll", EntryPoint = "SHGetImageList")]
    private static extern int SHGetImageList(
        int iImageList,
        ref Guid riid,
        out IImageList ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        ref Guid riid,
        out IntPtr ppv);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr hgdiobj, int cbBuffer, ref BITMAP lpvObject);

    [DllImport("gdi32.dll")]
    private static extern uint GetDIBits(
        IntPtr hdc,
        IntPtr hbmp,
        uint uStartScan,
        uint cScanLines,
        IntPtr lpvBits,
        ref BITMAPINFO lpbi,
        uint uUsage);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    /// <summary>
    /// IImageList の最小定義。GetIcon までのスロットを順序通り宣言する必要がある。
    /// </summary>
    [ComImport]
    [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageList
    {
      [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, out int pi);
      [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, out int pi);
      [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
      [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
      [PreserveSig] int AddMasked(IntPtr hbmImage, uint crMask, out int pi);
      [PreserveSig] int Draw(IntPtr pimldp);
      [PreserveSig] int Remove(int i);
      [PreserveSig] int GetIcon(int i, uint flags, out IntPtr picon);
    }

    /// <summary>
    /// IShellItemImageFactory の最小定義。GetImage のみ使用。
    /// </summary>
    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
      [PreserveSig] int GetImage(SIZE size, uint flags, out IntPtr phbm);
    }
  }
}