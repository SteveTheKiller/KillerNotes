"""Translates KillerNotes' WPF XAML into Linux/gen. Run it before every Linux build.
The translator itself is the family's, in Kit/wpf2ava.py; this file holds only what is KillerNotes'."""
import os, sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'Kit'))
import wpf2ava as w
w.configure()
w.themes_and_languages()
w.follow_named()
w.run('Controls.xaml',lambda:w.dictionary('Controls/Controls.xaml'))
w.run('AppStyles.xaml',lambda:w.dictionary('Controls/AppStyles.xaml'))
w.run('dialogs',lambda:[w.dialog('Controls/'+d) for d in('ConfirmDialog','PasswordDialog','AppSettingsDialog','FileDialog')])
w.run('parts',lambda:(w.write('Controls/DialogTitleBar.axaml',w.control(w.begin('Controls/DialogTitleBar'))),w.hooks('Controls/DialogTitleBar','KillerNotes.Controls','DialogTitleBar',True)))
w.report()
