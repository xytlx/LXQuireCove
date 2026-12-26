function Write-Entry($zip, $name, [string]$value) {
    $item = $zip.CreateEntry($name,[IO.Compression.CompressionLevel]::NoCompression)
    $output = $item.Open()
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($value)
        $output.Write($bytes,0,$bytes.Length)
    } finally { $output.Dispose() }
}

function New-Book([string]$path, [int]$number, [string]$fault='') {
    $s = [int][Math]::Floor($number / 10)
    $v = 1 + ($number % 10)
    $series = @('Amber Sound','Atlas of Rain','Cedar Coast','Distant Lanterns','Field Notes','Gärten im Mai','Les îles','潮汐纪事','北の灯','مرافئ')[$s]
    $author = @('Mira Vale','Emil Foss','林清禾','Samir Noor','Ada Reed','Elin Kühl','Élodie Ceris','唐望舒','青木 凪','نور حاتم')[$s]
    $leaf = @('The Glass Buoy','A Copper Tide','Houses of Salt','Where Pines Bend','The Paper Ferry','A Quiet Crossing','Soundings','The Last Headland','Small Hours','Under the Jetty')[$v-1]
    $title = if ($s -eq 0) { $leaf } elseif ($s -eq 7) { "潮间带手札 · $v" } else { "$leaf · $s" }
    $old = ($number % 2 -eq 0)
    $version = if ($old) { '2.0' } else { '3.0' }
    $index = if ($v -eq 3) { '2.5' } else { "$v" }
    $creators = "<dc:creator>$author</dc:creator>"
    if ($v -eq 2) { $creators += '<dc:creator>沈砚</dc:creator>' }
    if ($number -eq 58) { $creators = '' }
    $titles = if ($number -eq 46) { '' } else { "<dc:title>$title</dc:title>" }
    if ($old) {
        $extra = "<meta name='calibre:series' content='$series'/>"
        if ($v -ne 7) { $extra += "<meta name='calibre:series_index' content='$index'/>" }
        $nav = "<item id='ncx' href='nav.ncx' media-type='application/x-dtbncx+xml'/>"
        $toc = "toc='ncx'"
    } else {
        $extra = "<meta property='dcterms:modified'>2026-01-01T00:00:00Z</meta><meta property='belongs-to-collection' id='c'>$series</meta><meta refines='#c' property='collection-type'>series</meta>"
        if ($v -ne 8) { $extra += "<meta refines='#c' property='group-position'>$index</meta>" }
        $nav = "<item id='nav' href='nav.xhtml' properties='nav' media-type='application/xhtml+xml'/>"
        $toc = ''
    }
    if ($number -eq 94) { $extra = '' }
    if ($fault -eq 'long') { $titles = '<dc:title>' + ('雾 Sea ' * 90) + '</dc:title>' }
    if ($fault -eq 'collection') { $extra = "<meta property='belongs-to-collection' id='id'>Set</meta><meta refines='#id' property='collection-type'>set</meta>" }
    if ($fault -eq 'invalid-volume') { $extra = "<meta name='calibre:series' content='F'/><meta name='calibre:series_index' content='?'/>" }
    $container = "<container xmlns='urn:oasis:names:tc:opendocument:xmlns:container' version='1.0'><rootfiles><rootfile full-path='Book/info.opf' media-type='application/oebps-package+xml'/></rootfiles></container>"
    $opf = "<package xmlns='http://www.idpf.org/2007/opf' xmlns:dc='http://purl.org/dc/elements/1.1/' version='$version' unique-identifier='uid'><metadata><dc:identifier id='uid'>urn:example:quire:$number</dc:identifier><dc:language>en</dc:language>$titles$creators$extra</metadata><manifest><item id='p' href='page.xhtml' media-type='application/xhtml+xml'/>$nav</manifest><spine $toc><itemref idref='p'/></spine></package>"
    if ($fault -eq 'entity') { $opf = '<!DOCTYPE package [<!ENTITY x SYSTEM "urn:disabled">]>' + $opf }
    if ($fault -eq 'tooBig') { $opf += ' ' * 1100000 }
    if ($fault -eq 'escape') { $container = $container.Replace('Book/info','%2e%2e/info') }
    if ($fault -eq 'extraRoot') { $container = $container.Replace('</rootfiles>',"<rootfile full-path='../outside.opf'/></rootfiles>") }
    if ($fault -eq 'directoryEntity') { $container = '<!DOCTYPE container SYSTEM "urn:disabled">' + $container }
    if ($fault -eq 'href') { $opf = $opf.Replace('page.xhtml','../../outside') }
    if ($fault -eq 'remote') { $opf = $opf.Replace('page.xhtml','https://example.invalid/image.jpg') }
    $zip = [IO.Compression.ZipFile]::Open($path,[IO.Compression.ZipArchiveMode]::Create)
    try {
        Write-Entry $zip 'mimetype' 'application/epub+zip'
        Write-Entry $zip 'META-INF/container.xml' $container
        Write-Entry $zip 'Book/info.opf' $opf
        Write-Entry $zip 'Book/page.xhtml' "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Harbour</title></head><body><p>Wind sketch $number.</p></body></html>"
        if ($old) {
            Write-Entry $zip 'Book/nav.ncx' "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/' version='2005-1'><head><meta name='dtb:uid' content='urn:example:quire:$number'/></head><docTitle><text>$title</text></docTitle><navMap><navPoint id='p' playOrder='1'><navLabel><text>Sketch</text></navLabel><content src='page.xhtml'/></navPoint></navMap></ncx>"
        } else {
            Write-Entry $zip 'Book/nav.xhtml' "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body><nav epub:type='toc'><ol><li><a href='page.xhtml'>Sketch</a></li></ol></nav></body></html>"
        }
        if ($fault -eq 'protected') { Write-Entry $zip 'META-INF/encryption.xml' '<encryption/>' }
        if ($fault -eq 'rights') { Write-Entry $zip 'META-INF/rights.xml' '<rights/>' }
        if ($fault -eq 'deep') { Write-Entry $zip 'a/%2E%2E/file' 'rejected' }
        if ($fault -eq 'traversal') { Write-Entry $zip '../bad' 'rejected' }
        if ($fault -eq 'duplicate') { Write-Entry $zip 'Book/INFO.opf' $opf }
    } finally { $zip.Dispose() }
    if ($fault -eq 'localFlag') {
        $b = [IO.File]::ReadAllBytes($path)
        $b[6] = $b[6] -bor 1
        [IO.File]::WriteAllBytes($path,$b)
    }
    if ($fault -eq 'zipflag') {
        $b = [IO.File]::ReadAllBytes($path)
        $p = [BitConverter]::ToUInt32($b,$b.Length-6)
        $b[$p+8] = $b[$p+8] -bor 1
        [IO.File]::WriteAllBytes($path,$b)
    }
}

function New-Library([string]$root) {
    foreach ($f in 'North','South','North\Bay','South\溪谷') {
        [void][IO.Directory]::CreateDirectory((Join-Path $root $f))
    }
    for ($i=0; $i -lt 100; $i++) {
        $f = @('North','South','North\Bay','South\溪谷')[$i%4]
        New-Book (Join-Path $root ('{0}\folio-{1:000}.epub' -f $f,$i)) $i
    }
}
