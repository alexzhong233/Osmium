import 'dart:async';
import 'dart:convert';

import 'package:crypto/crypto.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'package:osmium_mobile/core/constants/osmium_constants.dart';
import 'package:osmium_mobile/core/models/account_models.dart';
import 'package:osmium_mobile/core/models/extended_display_spec.dart';
import 'package:osmium_mobile/core/models/osmium_settings.dart';
import 'package:osmium_mobile/core/models/remote_session_profile.dart';
import 'package:osmium_mobile/core/models/touch_key_layout.dart';
import 'package:osmium_mobile/core/i18n/osmium_l10n.dart';
import 'package:osmium_mobile/services/account/account_service.dart';
import 'package:osmium_mobile/services/session/remote_session_controller.dart';
import 'package:osmium_mobile/services/storage/touch_layout_store.dart';
import 'package:osmium_mobile/state/app_controller.dart';
import 'package:osmium_mobile/ui/session/widgets/touch_layout_editor.dart';
import 'package:osmium_mobile/ui/auth/captcha_webview_page.dart';
import 'package:osmium_mobile/ui/session/widgets/session_signals.dart';
import 'package:osmium_mobile/ui/session/widgets/session_view.dart';
import 'package:osmium_mobile/ui/session/widgets/virtual_keyboard_overlay.dart';

class RemoteSessionPage extends ConsumerStatefulWidget {
  const RemoteSessionPage({super.key, required this.request});

  final SessionConnectRequest request;

  @override
  ConsumerState<RemoteSessionPage> createState() => _RemoteSessionPageState();
}

class _RemoteSessionPageState extends ConsumerState<RemoteSessionPage> {
  late SessionConnectRequest _activeRequest = widget.request;
  late final RemoteSessionController _session;
  late final SessionSignals _signals;
  late final AppController _appController;
  bool _panelOpen = false;
  bool _closing = false;
  bool _reconnectingExtendedDisplay = false;

  /// Port mapping, a second-level page of the "操作" panel.
  bool _portMappingOpen = false;
  KeyboardOverlayMode _keyboardMode = KeyboardOverlayMode.none;

  // Virtual touch buttons (#11)
  final TouchLayoutStore _layoutStore = TouchLayoutStore();
  late final AccountService _touchAccountService;
  late final AccountRequestScope? _touchAccountScope;
  bool _touchBusy = true;
  int? _touchRevision;
  Map<String, String> _savedTouchPresets = const {};
  final List<String?> _touchPageCursors = [null];
  String? _touchNextCursor;
  int? _touchCloudTotal;
  bool _touchCloudPaged = false;
  String? _touchNotice;
  List<TouchLayoutPreset> _localTouchPresets = const [];
  List<TouchLayoutPreset> _touchPresets = defaultTouchLayoutPresets();
  String _touchActiveId = defaultTouchLayoutId;
  bool _touchEditing = false;
  bool _touchEnabled = false;
  bool _touchGameMode = true;
  bool _touchEditorOpen = false;
  String? _focusButtonId;

  @override
  void initState() {
    super.initState();
    final app = _appController = ref.read(appControllerProvider);
    _touchAccountService = app.accountService;
    _touchAccountScope = _touchAccountService.requestScope;
    final deviceId = widget.request.targetDeviceId;
    final profile = app.sessionProfileFor(deviceId);
    _session = RemoteSessionController(
      engine: ref.read(osmiumEngineProvider),
      platformBridge: ref.read(platformBridgeProvider),
      signaling: ref.read(signalingClientProvider),
      initialSettings: profile.apply(app.settings),
      profile: profile,
      onProfileChanged: (p) => app.saveSessionProfile(deviceId, p),
      solveCaptcha: _solveCaptcha,
      refreshAuthToken: app.refreshLtokenForRemoteConnect,
      onDesktopWallpaperReceived: (deviceId, bytes) {
        app.saveDeviceWallpaper(deviceId, bytes);
      },
    );
    _signals = SessionSignals(_session);
    _session.addListener(_onSessionEnded);

    unawaited(_loadTouchLayouts());
    scheduleMicrotask(_startConnect);
  }

  Future<void> _startConnect() async {
    if (!mounted || _closing) return;
    final app = ref.read(appControllerProvider);
    app.setRemoteSessionActive(true);
    app.recordConnectionHistory(
      deviceId: _activeRequest.targetDeviceId,
      deviceName: _activeRequest.targetDeviceName,
      savedAccessCode: _activeRequest.sameAccount
          ? ''
          : _activeRequest.accessCode,
      sameAccount: _activeRequest.sameAccount,
    );
    String ltoken = app.accountService.currentLtoken;
    final sess = app.accountService.session;
    if (app.accountService.isLoggedIn &&
        (ltoken.isEmpty ||
            sess == null ||
            sess.isLtokenExpiringSoon ||
            !app.signaling.isAccountAuthenticated)) {
      ltoken =
          (await app.refreshLtokenForRemoteConnect()) ??
          app.accountService.currentLtoken;
    } else {
      await app.accountService.ensureAuthenticated();
      ltoken = app.accountService.currentLtoken;
    }
    if (!mounted) return;
    await _session.connect(_activeRequest, ltoken: ltoken);
  }

  Future<bool> _solveCaptcha(AccountChallengeInfo challenge) async {
    if (!mounted) return false;
    final result = await Navigator.of(context).push<Map<String, dynamic>>(
      MaterialPageRoute(
        builder: (_) => CaptchaWebViewPage(
          challenge: challenge,
          accountService: ref.read(accountServiceProvider),
        ),
      ),
    );
    return result != null;
  }

  @override
  void dispose() {
    _session.removeListener(_onSessionEnded);
    _appController.setRemoteSessionActive(false);
    _signals.dispose();
    _session.dispose();
    super.dispose();
  }

  void _onSessionEnded() {
    if (_session.phase == SessionPhase.ended || _session.phase == SessionPhase.failed) {
      _appController.setRemoteSessionActive(false);
    }
    if (_session.phase == SessionPhase.ended &&
        !_closing &&
        !_reconnectingExtendedDisplay) {
      scheduleMicrotask(() {
        if (mounted && !_reconnectingExtendedDisplay) {
          unawaited(_exitSession());
        }
      });
    }
  }

  Future<void> _applyExtendedDisplayConfig({
    ExtendedDisplayScalePreset? scalePreset,
    ExtendedDisplayOrientation? orientation,
    int? maxFps,
  }) async {
    if (_reconnectingExtendedDisplay) return;
    _updateSettings(
      _session.settings.copyWith(
        extendedDisplayScalePreset: scalePreset,
        extendedDisplayOrientation: orientation,
        extendedDisplayMaxFps: maxFps,
      ),
    );
    final metrics = await _session.platformBridge.getDisplayMetrics();
    if (!mounted) return;
    final spec = resolveExtendedDisplaySpec(
      metrics: metrics,
      scalePreset: _session.settings.extendedDisplayScalePreset,
      orientation: _session.settings.extendedDisplayOrientation,
      maxFps: _session.settings.extendedDisplayMaxFps,
    );
    _closePanel();
    _reconnectingExtendedDisplay = true;
    try {
      await _session.disconnect();
      _activeRequest = _activeRequest.copyWith(
        extendedDisplayWidth: spec.width,
        extendedDisplayHeight: spec.height,
        extendedDisplayRefreshRate: spec.refreshRate,
        extendedDisplayPhysicalWidthMm: spec.physicalWidthMm,
        extendedDisplayPhysicalHeightMm: spec.physicalHeightMm,
        extendedDisplayPortrait: spec.isPortrait,
        extendedDisplayInviteId: '',
      );
      await _startConnect();
    } finally {
      _reconnectingExtendedDisplay = false;
    }
  }

  Future<void> _toggleExtendedDisplayOrientation() async {
    final next = _session.settings.extendedDisplayOrientation ==
            ExtendedDisplayOrientation.landscape
        ? ExtendedDisplayOrientation.portrait
        : ExtendedDisplayOrientation.landscape;
    await _applyExtendedDisplayConfig(orientation: next);
  }

  Future<void> _exitSession() async {
    if (_closing) return;
    _closing = true;
    try {
      await _session.disconnect();
    } finally {
      if (mounted) {
        final route = ModalRoute.of(context);
        final navigator = route?.navigator;
        if (route != null && navigator != null) {
          if (route.isCurrent) {
            navigator.pop();
          } else if (route.isActive) {
            navigator.removeRoute(route);
          }
        }
      }
    }
  }

  void _updateSettings(OsmiumSettings next) {
    final changed = RemoteSessionProfile.diff(_session.settings, next);
    _session.applySettings(next);
    if (changed.isEmpty) return;
    final app = ref.read(appControllerProvider);
    _session.profile.settings.addAll(changed);
    app.saveSessionProfile(widget.request.targetDeviceId, _session.profile);
    app.updateSettingsFromSession(changed);
    setState(() {});
  }

  String? get _touchStorageScope {
    final scope = _touchAccountScope;
    return scope == null ? null : jsonEncode([scope.baseUrl, scope.userId]);
  }

  List<TouchLayoutPreset> _customTouchPresets(
    List<TouchLayoutPreset> presets,
  ) => presets.where((preset) => !preset.builtIn).toList();

  Map<String, String> _encodeTouchPresets(List<TouchLayoutPreset> presets) => {
    for (final preset in presets) preset.id: jsonEncode(preset.toJson()),
  };

  Future<void> _loadTouchLayouts() async {
    try {
      final loaded = await _layoutStore.load(accountScope: _touchStorageScope);
      if (!mounted) return;
      setState(() {
        _touchPresets = loaded.presets;
        _savedTouchPresets = _encodeTouchPresets(
          _customTouchPresets(loaded.presets),
        );
        _touchActiveId = loaded.activeId;
        _touchEnabled = loaded.enabled;
        _touchGameMode = loaded.gameMode;
      });
      if (_touchAccountScope != null) {
        final local = await _layoutStore.load();
        if (!mounted) return;
        _localTouchPresets = [
          for (final preset in _customTouchPresets(local.presets))
            preset.duplicate(
              id: 'local-${sha256.convert(utf8.encode(preset.id))}',
            ),
        ];
        if (await _refreshTouchCloud() &&
            _touchCloudPaged &&
            !defaultTouchLayoutPresets().any((preset) => preset.id == _touchActiveId)) {
          unawaited(_touchAccountService.markTouchLayoutUsed(
            _touchAccountScope, _touchActiveId, recordUsage: _touchEnabled,
          ));
        }
      }
    } finally {
      if (mounted) setState(() => _touchBusy = false);
    }
  }

  Future<bool> _refreshTouchCloud({String? cursor}) async {
    final scope = _touchAccountScope;
    if (scope == null) return false;
    final response = await _touchAccountService.fetchTouchLayouts(scope, cursor: cursor);
    if (!mounted) return false;
    final snapshot = response.data;
    if (!response.ok || snapshot == null) {
      _showTouchNotice(context.l10n.touchLayoutsOffline);
      return false;
    }
    final builtIns = defaultTouchLayoutPresets();
    final visible = [...builtIns, ...snapshot.presets];
    if (snapshot.paged && !visible.any((preset) => preset.id == _touchActiveId)) {
      final active = await _touchAccountService.fetchTouchLayout(scope, _touchActiveId);
      if (!mounted) return false;
      if (active.ok && active.data != null) visible.add(active.data!);
    }
    setState(() {
      _touchRevision = snapshot.revision;
      _touchNextCursor = snapshot.nextCursor;
      _touchCloudTotal = snapshot.total;
      _touchCloudPaged = snapshot.paged;
      _savedTouchPresets = _encodeTouchPresets(_customTouchPresets(visible));
      _touchPresets = visible;
      if (!_touchPresets.any((preset) => preset.id == _touchActiveId)) {
        _touchActiveId = defaultTouchLayoutId;
      }
      _touchEditing = false;
      _touchNotice = null;
    });
    await _cacheTouchLayouts();
    return true;
  }

  Future<void> _reloadTouchCloud({int direction = 0}) async {
    if (_touchBusy || _touchEditing ||
        (direction > 0 && _touchNextCursor == null) ||
        (direction < 0 && _touchPageCursors.length < 2)) {
      return;
    }
    final String? cursor;
    if (direction > 0) {
      cursor = _touchNextCursor;
    } else if (direction < 0) {
      cursor = _touchPageCursors[_touchPageCursors.length - 2];
    } else {
      cursor = null;
    }
    setState(() => _touchBusy = true);
    try {
      if (await _refreshTouchCloud(cursor: cursor) && mounted) {
        if (direction > 0) {
          _touchPageCursors.add(cursor);
        } else if (direction < 0) {
          _touchPageCursors.removeLast();
        } else {
          _touchPageCursors
            ..clear()
            ..add(null);
        }
      }
    } finally {
      if (mounted) setState(() => _touchBusy = false);
    }
  }

  Future<void> _cacheTouchLayouts() => _layoutStore.save(
    _touchPresets,
    _touchActiveId,
    enabled: _touchEnabled,
    gameMode: _touchGameMode,
    accountScope: _touchStorageScope,
  );

  void _showTouchNotice(String message) {
    if (!mounted) return;
    setState(() => _touchNotice = message);
    if (!_touchEditorOpen) {
      ScaffoldMessenger.maybeOf(context)
          ?.showSnackBar(SnackBar(content: Text(message)));
    }
  }

  List<TouchButtonSpec> get _activeTouchButtons {
    for (final preset in _touchPresets) {
      if (preset.id == _touchActiveId) return preset.buttons;
    }
    return const <TouchButtonSpec>[];
  }

  Future<bool> _saveTouchLayouts(
    List<TouchLayoutPreset> presets,
    String activeId, {
    bool? enabled,
    bool? gameMode,
  }) async {
    if (_touchBusy || !mounted) return false;
    setState(() {
      _touchBusy = true;
      _touchNotice = null;
    });
    try {
      final custom = _customTouchPresets(presets);
      if (!_touchCloudPaged && custom.length > TouchLayoutPreset.maxSaved) {
        _showTouchNotice(context.l10n.touchLayoutLimit(TouchLayoutPreset.maxSaved));
        return false;
      }
      if (custom.any(
        (preset) =>
            utf8.encode(jsonEncode(preset.toJson())).length >
            TouchLayoutPreset.maxBytes,
      )) {
        _showTouchNotice(context.l10n.touchLayoutTooLarge);
        return false;
      }

      final encoded = _encodeTouchPresets(custom);
      final scope = _touchAccountScope;
      final upserts = custom
          .where((preset) => encoded[preset.id] != _savedTouchPresets[preset.id])
          .toList();
      final removes = _savedTouchPresets.keys
          .where((id) => !encoded.containsKey(id))
          .toList();
      if (scope != null && (upserts.isNotEmpty || removes.isNotEmpty)) {
        final revision = _touchRevision;
        if (revision == null) {
          if (await _refreshTouchCloud() && mounted) {
            _showTouchNotice(context.l10n.touchLayoutsConflict);
          }
          return false;
        }
        final result = _touchCloudPaged
            ? await _touchAccountService.saveTouchLayoutChanges(scope, revision, upserts, removes)
            : await _touchAccountService.saveTouchLayouts(scope, revision, custom);
        if (!mounted) return false;
        if (!result.ok || result.data == null) {
          if (result.code == OsmiumErrorCode.concurrentOperation) {
            if (await _refreshTouchCloud() && mounted) {
              _showTouchNotice(context.l10n.touchLayoutsConflict);
            }
          } else {
            _showTouchNotice(switch (result.code) {
              OsmiumErrorCode.touchLayoutLimitExceeded =>
                context.l10n.touchLayoutLimit(
                  _touchCloudPaged ? TouchLayoutPreset.maxAccountSaved : TouchLayoutPreset.maxSaved,
                ),
              OsmiumErrorCode.payloadTooLarge =>
                context.l10n.touchLayoutTooLarge,
              _ => context.l10n.touchLayoutsSaveFailed,
            });
          }
          return false;
        }
        _touchRevision = result.data!.revision;
        _touchCloudTotal = result.data!.total ?? custom.length;
      }
      final activeChanged = _touchActiveId != activeId;
      final visible = _touchCloudPaged && custom.length > TouchLayoutPreset.cloudPageSize
          ? [
              ...defaultTouchLayoutPresets(),
              ...custom.where((preset) => preset.id == activeId),
              ...custom.where((preset) => preset.id != activeId).take(TouchLayoutPreset.cloudPageSize - 1),
            ]
          : presets;
      setState(() {
        _savedTouchPresets = _encodeTouchPresets(_customTouchPresets(visible));
        _touchPresets = visible;
        _touchActiveId = activeId;
        if (enabled != null) _touchEnabled = enabled;
        if (gameMode != null) _touchGameMode = gameMode;
      });
      if (scope != null && _touchCloudPaged && (activeChanged || enabled == true) &&
          custom.any((preset) => preset.id == activeId)) {
        unawaited(_touchAccountService.markTouchLayoutUsed(scope, activeId, recordUsage: _touchEnabled));
      }
      await _cacheTouchLayouts();
      return true;
    } finally {
      if (mounted) setState(() => _touchBusy = false);
    }
  }

  List<TouchLayoutPreset> get _unimportedLocalTouchPresets {
    final existing = _touchPresets.map((preset) => preset.id).toSet();
    return _localTouchPresets
        .where((preset) => !existing.contains(preset.id))
        .toList();
  }

  void _importLocalTouchPresets() {
    final local = _unimportedLocalTouchPresets;
    if (local.isNotEmpty) {
      unawaited(
        _saveTouchLayouts([..._touchPresets, ...local], local.first.id),
      );
    }
  }

  Future<void> _applyTouchEditing() async {
    if (await _saveTouchLayouts(_touchPresets, _touchActiveId) && mounted) {
      setState(() => _touchEditing = false);
    }
  }

  void _setTouchEditing(bool editing) {
    if (!mounted ||
        _touchBusy ||
        (editing &&
            !_touchPresets.any(
              (preset) => preset.id == _touchActiveId && !preset.builtIn,
            ))) {
      return;
    }
    setState(() => _touchEditing = editing);
  }

  void _updateTouchButtons(List<TouchButtonSpec> buttons) {
    if (_touchBusy || !mounted) return;
    final presets = _touchPresets
        .map(
          (preset) => preset.id == _touchActiveId && !preset.builtIn
              ? preset.copyWith(buttons: buttons)
              : preset,
        )
        .toList();
    if (_touchEditing) {
      setState(() => _touchPresets = presets);
    } else {
      unawaited(_saveTouchLayouts(presets, _touchActiveId));
    }
  }

  /// The rail's 键位 button is the panel's only toggle: there is no close icon
  /// inside the panel, so a second tap on the same rail button hides it.
  void _toggleTouchEditor() {
    if (!mounted) return;
    setState(() {
      _touchEditorOpen = !_touchEditorOpen;
      _focusButtonId = null;
      if (_touchEditorOpen) {
        _panelOpen = false;
        _keyboardMode = KeyboardOverlayMode.none;
        _portMappingOpen = false;
      }
    });
  }

  void _closeTouchEditor() {
    if (!mounted || !_touchEditorOpen) return;
    setState(() {
      _touchEditorOpen = false;
      _focusButtonId = null;
    });
  }

  /// Long press on a button (with the layout editor open, or while the layout
  /// is being dragged) opens the editor's level-2 view for that button.
  void _openButtonEditor(TouchButtonSpec button) {
    if (!mounted) return;
    if (!_touchEditorOpen && !_touchEditing) return;
    setState(() {
      _touchEditorOpen = true;
      _focusButtonId = button.id;
    });
  }

  void _toggleControlMode() {
    final cur = _session.settings;
    final nextMode = cur.controlMode == ControlMode.directTouch
        ? ControlMode.precisionMouse
        : ControlMode.directTouch;
    _updateSettings(cur.copyWith(controlMode: nextMode));
  }

  void _openPanel() {
    setState(() {
      _keyboardMode = KeyboardOverlayMode.none;
      _panelOpen = true;
      _touchEditorOpen = false;
      _portMappingOpen = false;
      _focusButtonId = null;
    });
  }

  void _closePanel() {
    if (_panelOpen) setState(() => _panelOpen = false);
  }

  /// Opens the port mapping page; the control panel has already closed itself.
  void _openPortMapping() {
    if (!mounted) return;
    setState(() {
      _panelOpen = false;
      _touchEditorOpen = false;
      _focusButtonId = null;
      _keyboardMode = KeyboardOverlayMode.none;
      _portMappingOpen = true;
    });
  }

  void _closePortMapping() {
    if (_portMappingOpen) setState(() => _portMappingOpen = false);
  }

  void _setKeyboardMode(KeyboardOverlayMode mode) {
    setState(() {
      if (mode != KeyboardOverlayMode.none) {
        _panelOpen = false;
        _touchEditorOpen = false;
        _portMappingOpen = false;
        _focusButtonId = null;
      }
      _keyboardMode = mode;
    });
  }

  @override
  Widget build(BuildContext context) {
    final settings = _session.settings;

    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) async {
        if (didPop) return;
        if (_touchEditorOpen) {
          _closeTouchEditor();
          return;
        }
        if (_portMappingOpen) {
          _closePortMapping();
          return;
        }
        if (_panelOpen) {
          _closePanel();
          return;
        }
        if (_keyboardMode != KeyboardOverlayMode.none) {
          setState(() => _keyboardMode = KeyboardOverlayMode.none);
          return;
        }
        await _exitSession();
      },
      child: Scaffold(
        backgroundColor: Colors.black,
        resizeToAvoidBottomInset: false,
        body: Stack(
          children: [
            SessionView(
              controller: _session,
              signals: _signals,
              settings: settings,
              panelOpen: _panelOpen,
              portMappingOpen: _portMappingOpen,
              onOpenPortMapping: _openPortMapping,
              onClosePortMapping: _closePortMapping,
              keyboardMode: _keyboardMode,
              onOpenPanel: _openPanel,
              onClosePanel: _closePanel,
              onToggleControlMode: _toggleControlMode,
              onKeyboardModeChanged: _setKeyboardMode,
              onSettingsChanged: _updateSettings,
              onApplyExtendedDisplayConfig: _applyExtendedDisplayConfig,
              onToggleExtendedDisplayOrientation:
                  _toggleExtendedDisplayOrientation,
              touchButtons: _activeTouchButtons,
              touchEnabled: _touchEnabled,
              touchGameMode: _touchGameMode,
              touchEditing: _touchEditing,
              onTouchButtonsChanged: _updateTouchButtons,
              onTouchEditingChanged: _setTouchEditing,
              onOpenTouchEditor: _toggleTouchEditor,
              onEditTouchButton: _openButtonEditor,
              onApplyTouchEditing: _applyTouchEditing,
              touchTapMode: _session.settings.touchTapMode,
              onTapModeChanged: (value) {
                if (!mounted) return;
                _updateSettings(
                  _session.settings.copyWith(touchTapMode: value),
                );
              },
              touchEditorOpen: _touchEditorOpen,
              onCloseTouchEditor: _closeTouchEditor,
              onDisconnect: _exitSession,
              onRetry: _startConnect,
            ),
            // Kept mounted so the panel can slide back into the rail when the
            // 键位 rail button is tapped again.
            TouchLayoutEditorSheet(
              visible: _touchEditorOpen,
              presets: _touchPresets,
              activeId: _touchActiveId,
              editing: _touchEditing,
              enabled: _touchEnabled,
              gameMode: _touchGameMode,
              onChanged: _saveTouchLayouts,
              onEditingChanged: _setTouchEditing,
              onEnabledChanged: (enabled) {
                if (!mounted) return;
                unawaited(
                  _saveTouchLayouts(
                    _touchPresets,
                    _touchActiveId,
                    enabled: enabled,
                  ),
                );
              },
              onGameModeChanged: (gameMode) {
                if (!mounted) return;
                unawaited(
                  _saveTouchLayouts(
                    _touchPresets,
                    _touchActiveId,
                    gameMode: gameMode,
                  ),
                );
              },
              onClose: _closeTouchEditor,
              onApply: _applyTouchEditing,
              syncBusy: _touchBusy,
              syncNotice: _touchNotice,
              onSync: _touchAccountScope == null ? null : _reloadTouchCloud,
              cloudTotal: _touchCloudPaged ? _touchCloudTotal : null,
              onPreviousCloudPage: _touchPageCursors.length > 1
                  ? () => _reloadTouchCloud(direction: -1)
                  : null,
              onNextCloudPage: _touchNextCursor != null
                  ? () => _reloadTouchCloud(direction: 1)
                  : null,
              onImportLocal: _unimportedLocalTouchPresets.isEmpty
                  ? null
                  : _importLocalTouchPresets,
              focusButtonId: _focusButtonId,
            ),
          ],
        ),
      ),
    );
  }
}
