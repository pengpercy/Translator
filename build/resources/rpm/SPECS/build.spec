Name: Translator
Version: %_version
Release: 1
Summary: Native macOS-style Cross-Platform AI Translation Tool
License: MIT
URL: https://github.com/pengpercy/Translator
Source: https://github.com/pengpercy/Translator/archive/refs/tags/v%_version.tar.gz
Requires: libX11.so.6()(%{__isa_bits}bit)
Requires: libSM.so.6()(%{__isa_bits}bit)
Requires: libicu
Requires: xdg-utils

%define _build_id_links none
%define _binary_payload w9.xzdio

%description
Cross-Platform AI Translation Tool with language detection, word dictionary mode, and local translation history.

%install
mkdir -p %{buildroot}/opt/Translator
mkdir -p %{buildroot}/%{_bindir}
mkdir -p %{buildroot}/usr/share/applications
mkdir -p %{buildroot}/usr/share/icons
cp -r %{_topdir}/../../Translator/* %{buildroot}/opt/Translator/
ln -rsf %{buildroot}/opt/Translator/Translator %{buildroot}/%{_bindir}
cp -r %{_topdir}/../_common/applications %{buildroot}/%{_datadir}
cp -r %{_topdir}/../_common/icons %{buildroot}/%{_datadir}
chmod 755 -R %{buildroot}/opt/Translator
chmod 755 %{buildroot}/%{_datadir}/applications/Translator.desktop

%files
%dir /opt/Translator/
/opt/Translator/*
/usr/share/applications/Translator.desktop
/usr/share/icons/*
%{_bindir}/Translator

%changelog
# skip
