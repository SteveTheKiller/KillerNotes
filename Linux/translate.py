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
w.run('dialogs',lambda:[w.dialog('Controls/'+d) for d in('ConfirmDialog','PasswordDialog','AppSettingsDialog','FileDialog')])
w.run('parts',lambda:(w.write('Controls/DialogTitleBar.axaml',w.control(w.begin('Controls/DialogTitleBar'))),w.hooks('Controls/DialogTitleBar','KillerNotes.Controls','DialogTitleBar',True)))
w.report()
