"""Translates KillerNotes' WPF XAML into Linux/gen. Run it before every Linux build.
The translator itself is the family's, in Kit/wpf2ava.py; this file holds only what is KillerNotes'."""
import os, sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'Kit'))
import wpf2ava as w
w.configure()
w.themes_and_languages()
w.follow_named()
# The part of Controls.xaml the Linux app uses: the keys the translated files and the compiled code name, and the
# styles every control of a type takes. A key that is not here is not translated, so a new use has to add it.
# The kit's own .axaml.txt files supply BareScrollViewer, ShadowScrollViewer and TooltipTextConverter.
CONTROLS={'AccentDot','BareButton','BrandSansFont','Card','CardCaptionWidth','CardLabel','CardMenu','CardQuickButton',
 'CardSegment','CardSlot','CardSwatch','CardToggle','ChromeButton','ChromeCloseButton','DangerRed','DarkDataGridCell','DarkTextBox',
 'DetailsTemplate','DialogCard','DialogPickerTextBox','FlyoutCard','FlyoutGrain','GrainTileBrush','IconTemplate','IsGlyphContent',
 'MenuIcon','MenuRowButton','OutlineButton','OutlineInkVisibility','OutlineRestBrush','OverlayCloseButton','PanelIconGrid','PanelListCols',
 'PanelMenuItem','PanelStack','PickerColBtn','PickerMeta','PickerName','PickerPlaceRow','PickerRow','PickerRowContent','PickerViewBtn',
 'PrimaryButton','RailButton','RowTemplate','ScrollBottomCue','ScrollBottomCueBrush','ScrollCueBase','ScrollEdgeVisibility','ScrollLeftCue',
 'ScrollLeftCueBrush','ScrollRightCue','ScrollTopCue','SurfaceButton','TextInputContextMenu','ThemeCheck','ThemeRadio',
 'ThinSlider','TitleNameButton','ToolbarButton','ViewToggleBtn','WordmarkAccentFont','WordmarkFont',
 'TextBox','ComboBox','ComboBoxItem','CheckBox','RadioButton','DarkComboItem','DarkComboBox','DarkDataGridRow'}
w.run('Controls.xaml (used part)',lambda:w.dictionary('Controls/Controls.xaml',CONTROLS))
def rewritten(*pairs):
    """Changes the text of a translated file as it is written; a pair that no longer matches stops the build."""
    real=w.write
    def write(p,s):
        if p.endswith('.axaml'):
            for a,b in pairs:
                if a not in s: raise SystemExit('translate: %s no longer has %s'%(p,a))
                s=s.replace(a,b); w.hand['rewritten']+=1
        real(p,s)
    return write
def but(f,*pairs):
    def go():
        real=w.write; w.write=rewritten(*pairs)
        try: f()
        finally: w.write=real
    return go
# The edit-field template serves the text and password boxes, which are both TextBox here, and names their properties.
w.run('AppStyles.xaml',but(lambda:w.dictionary('Controls/AppStyles.xaml'),
    ('<ControlTemplate TargetType="TemplatedControl" x:Key="EditFieldTemplate">','<ControlTemplate TargetType="TextBox" x:Key="EditFieldTemplate">')))
def main_window():
    load=w.load
    def named(p):
        e=load(p)
        # The ink is drawn by a Border here, so a grid that carries it gets one behind its content.
        for g in list(e.getElementsByTagName('Grid')):
            if not g.getAttribute('controls:ThemeMotif.Part'): continue
            face=e.ownerDocument.createElement('Border'); face.setAttribute('IsHitTestVisible','False')
            for side in('Row','Column'): face.setAttribute('Grid.%sSpan'%side,'99')
            for k in('Background','controls:ThemeMotif.Part','controls:ThemeMotif.BaseBrush'):
                if g.hasAttribute(k): face.setAttribute(k,g.getAttribute(k)); g.removeAttribute(k)
            if face.hasAttribute('Background'): g.setAttribute('Background','Transparent')
            first=next((k for k in w.kids(g) if not k.tagName.startswith('Grid.')),None)
            g.insertBefore(face,first); w.hand['ink behind a grid']+=1
        # The note editor is Surface on Linux: the RichTextBox and its adorner layer leave an empty host that the
        # window's Linux half fills.
        for a in list(e.getElementsByTagName('AdornerDecorator')):
            if a.getAttribute('x:Name')!='EditorAdornerHost': continue
            host=e.ownerDocument.createElement('Border'); host.setAttribute('x:Name','EditorHost'); host.setAttribute('Grid.Column','1')
            a.parentNode.replaceChild(host,a); w.hand['editor host']+=1
        # Its format buttons run commands of the RichTextBox there; Linux/Editor.Tools.Linux.cs hooks their clicks.
        for b in list(e.getElementsByTagName('Button')):
            if not b.getAttribute('Command').startswith('EditingCommands.'): continue
            b.removeAttribute('Command'); b.removeAttribute('CommandTarget'); w.hand['format button']+=1
        if not w.hand['editor host']: raise SystemExit('translate: MainWindow.xaml no longer has EditorAdornerHost')
        return e
    w.load=named; w.window('Shell/MainWindow'); w.load=load
w.run('MainWindow.xaml',main_window)
w.run('NoteTabStrip.xaml',lambda:(w.write('Shell/NoteTabStrip.axaml',w.control(w.begin('Shell/NoteTabStrip'))),w.hooks('Shell/NoteTabStrip','KillerNotes.Shell','NoteTabStrip',True)))
w.run('dialogs',lambda:[w.dialog('Controls/'+d) for d in('ConfirmDialog','PasswordDialog','AppSettingsDialog','FileDialog','BackupDialog',
    'DatabasesDialog','GroupManagerWindow','InputDialog','QuickNoteWindow','TagsDialog')])
def history():
    load=w.load
    def hosted(p):
        # The old version is shown by the note view, which the dialog's Linux half puts in here.
        e=load(p); box=next((b for b in e.getElementsByTagName('RichTextBox') if b.getAttribute('x:Name')=='Preview'),None)
        if box is None: raise SystemExit('translate: HistoryDialog.xaml no longer has its Preview')
        host=e.ownerDocument.createElement('Border'); host.setAttribute('x:Name','PreviewHost'); box.parentNode.replaceChild(host,box)
        return e
    w.load=hosted; w.dialog('Controls/HistoryDialog'); w.load=load
w.run('HistoryDialog.xaml',history)
w.run('parts',lambda:(w.write('Controls/DialogTitleBar.axaml',w.control(w.begin('Controls/DialogTitleBar'))),w.hooks('Controls/DialogTitleBar','KillerNotes.Controls','DialogTitleBar',True)))
w.report()
