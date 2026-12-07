import 'package:flutter/material.dart';

import 'package:osmium_mobile/core/i18n/osmium_l10n.dart';
import 'package:osmium_mobile/core/models/extended_display_spec.dart';
import 'package:osmium_mobile/core/models/osmium_settings.dart';
import 'package:osmium_mobile/services/engine/platform_bridge.dart';
import 'package:osmium_mobile/services/signaling/signaling_client.dart';

typedef ExtendedDisplayDialogResult = ({
  ResolvedExtendedDisplaySpec spec,
  ExtendedDisplayScalePreset scalePreset,
  ExtendedDisplayOrientation orientation,
  int maxFps,
  bool viewOnly,
});

const List<int> _fpsOptions = [0, 60, 90, 120];

const List<ExtendedDisplayScalePreset> _scaleOptions = [
  ExtendedDisplayScalePreset.native,
  ExtendedDisplayScalePreset.comfortable,
  ExtendedDisplayScalePreset.fhd1080p,
  ExtendedDisplayScalePreset.qhd1440p,
];

const List<ExtendedDisplayOrientation> _orientationOptions = [
  ExtendedDisplayOrientation.landscape,
  ExtendedDisplayOrientation.portrait,
  ExtendedDisplayOrientation.followDevice,
];

/// Lets the user pick the extended display geometry before answering a host's
/// invite. Returns null when the invite is declined.
Future<ExtendedDisplayDialogResult?> showExtendedDisplayInviteDialog(
  BuildContext context,
  ExtendedDisplayInviteEvent invite, {
  NativeDisplayMetrics? metrics,
  required OsmiumSettings currentSettings,
}) {
  return showDialog<ExtendedDisplayDialogResult>(
    context: context,
    barrierDismissible: false,
    builder: (dialogContext) => _ExtendedDisplayOptionsDialog(
      badge: dialogContext.l10n.wirelessExtendedDisplay,
      title: invite.hostDeviceName,
      bodyBuilder: (l10n, spec) => l10n.extendedDisplayInviteBody(
        invite.hostDeviceName,
        spec.height,
        spec.refreshRate,
        spec.width,
      ),
      cancelLabel: dialogContext.l10n.decline,
      confirmLabel: dialogContext.l10n.useAsExtendedDisplay,
      metrics: metrics,
      currentSettings: currentSettings,
    ),
  );
}

/// Lets the user pick the extended display geometry when launching from a
/// device card. Returns null when the user cancels.
Future<ExtendedDisplayDialogResult?> showExtendedDisplayLaunchDialog(
  BuildContext context, {
  required String deviceName,
  NativeDisplayMetrics? metrics,
  required OsmiumSettings currentSettings,
}) {
  return showDialog<ExtendedDisplayDialogResult>(
    context: context,
    barrierDismissible: false,
    builder: (dialogContext) => _ExtendedDisplayOptionsDialog(
      badge: dialogContext.l10n.wirelessExtendedDisplay,
      title: dialogContext.l10n.extDisplayLaunchTitle,
      bodyBuilder: (l10n, spec) => l10n.extDisplayLaunchBody(
        deviceName,
        spec.height,
        spec.refreshRate,
        spec.width,
      ),
      cancelLabel: dialogContext.l10n.actionCancel,
      confirmLabel: dialogContext.l10n.extDisplayConnectNow,
      metrics: metrics,
      currentSettings: currentSettings,
    ),
  );
}

class _ExtendedDisplayOptionsDialog extends StatefulWidget {
  const _ExtendedDisplayOptionsDialog({
    required this.badge,
    required this.title,
    required this.bodyBuilder,
    required this.cancelLabel,
    required this.confirmLabel,
    required this.metrics,
    required this.currentSettings,
  });

  final String badge;
  final String title;
  final String Function(AppLocalizations l10n, ResolvedExtendedDisplaySpec spec)
  bodyBuilder;
  final String cancelLabel;
  final String confirmLabel;
  final NativeDisplayMetrics? metrics;
  final OsmiumSettings currentSettings;

  @override
  State<_ExtendedDisplayOptionsDialog> createState() =>
      _ExtendedDisplayOptionsDialogState();
}

class _ExtendedDisplayOptionsDialogState
    extends State<_ExtendedDisplayOptionsDialog> {
  late ExtendedDisplayScalePreset _scalePreset =
      widget.currentSettings.extendedDisplayScalePreset;
  late ExtendedDisplayOrientation _orientation =
      widget.currentSettings.extendedDisplayOrientation;
  late int _maxFps = _fpsOptions.contains(
    widget.currentSettings.extendedDisplayMaxFps,
  )
      ? widget.currentSettings.extendedDisplayMaxFps
      : 0;
  late bool _viewOnly = widget.currentSettings.extendedDisplayViewOnly;

  ResolvedExtendedDisplaySpec get _spec => resolveExtendedDisplaySpec(
    metrics: widget.metrics,
    scalePreset: _scalePreset,
    orientation: _orientation,
    maxFps: _maxFps,
  );

  void _confirm() {
    final spec = _spec;
    Navigator.of(context).pop<ExtendedDisplayDialogResult>((
      spec: spec,
      scalePreset: _scalePreset,
      orientation: _orientation,
      maxFps: _maxFps,
      viewOnly: _viewOnly,
    ));
  }

  String _scaleLabel(AppLocalizations l10n, ExtendedDisplayScalePreset value) =>
      switch (value) {
        ExtendedDisplayScalePreset.native => l10n.extDisplayPresetNative,
        ExtendedDisplayScalePreset.comfortable =>
          l10n.extDisplayPresetComfortable,
        ExtendedDisplayScalePreset.fhd1080p => l10n.extDisplayPreset1080p,
        ExtendedDisplayScalePreset.qhd1440p => l10n.extDisplayPreset1440p,
      };

  String _orientationLabel(
    AppLocalizations l10n,
    ExtendedDisplayOrientation value,
  ) => switch (value) {
    ExtendedDisplayOrientation.landscape => l10n.landscape,
    ExtendedDisplayOrientation.portrait => l10n.portrait,
    ExtendedDisplayOrientation.followDevice => l10n.extDisplayOrientationFollow,
  };

  String _fpsLabel(AppLocalizations l10n, int value) =>
      value <= 0 ? l10n.extDisplayRefreshAuto : '$value Hz';

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final l10n = context.l10n;

    return AlertDialog(
      title: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        mainAxisSize: MainAxisSize.min,
        children: [
          Container(
            padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 3),
            decoration: BoxDecoration(
              color: theme.colorScheme.primaryContainer,
              borderRadius: BorderRadius.circular(999),
            ),
            child: Text(
              widget.badge,
              style: theme.textTheme.labelSmall?.copyWith(
                color: theme.colorScheme.onPrimaryContainer,
                fontWeight: FontWeight.w600,
              ),
            ),
          ),
          const SizedBox(height: 8),
          Text(widget.title),
        ],
      ),
      content: SizedBox(
        width: double.maxFinite,
        child: SingleChildScrollView(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(
                widget.bodyBuilder(l10n, _spec),
                style: theme.textTheme.bodyMedium?.copyWith(height: 1.5),
              ),
              const SizedBox(height: 16),
              _ChoiceSection<ExtendedDisplayScalePreset>(
                label: l10n.extDisplayScaleLabel,
                options: _scaleOptions,
                selected: _scalePreset,
                labelFor: (value) => _scaleLabel(l10n, value),
                onSelected: (value) => setState(() => _scalePreset = value),
              ),
              const SizedBox(height: 14),
              _ChoiceSection<int>(
                label: l10n.extDisplayRefreshCapLabel,
                options: _fpsOptions,
                selected: _maxFps,
                labelFor: (value) => _fpsLabel(l10n, value),
                onSelected: (value) => setState(() => _maxFps = value),
              ),
              const SizedBox(height: 14),
              _ChoiceSection<ExtendedDisplayOrientation>(
                label: l10n.extDisplayOrientationLabel,
                options: _orientationOptions,
                selected: _orientation,
                labelFor: (value) => _orientationLabel(l10n, value),
                onSelected: (value) => setState(() => _orientation = value),
              ),
              SwitchListTile.adaptive(
                contentPadding: EdgeInsets.zero,
                value: _viewOnly,
                title: Text(
                  l10n.extDisplayPureDisplayMode,
                  style: theme.textTheme.bodyMedium,
                ),
                onChanged: (value) => setState(() => _viewOnly = value),
              ),
            ],
          ),
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: Text(widget.cancelLabel),
        ),
        FilledButton(
          onPressed: _confirm,
          child: Text(widget.confirmLabel),
        ),
      ],
    );
  }
}

class _ChoiceSection<T> extends StatelessWidget {
  const _ChoiceSection({
    required this.label,
    required this.options,
    required this.selected,
    required this.labelFor,
    required this.onSelected,
  });

  final String label;
  final List<T> options;
  final T selected;
  final String Function(T value) labelFor;
  final ValueChanged<T> onSelected;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          label,
          style: theme.textTheme.labelLarge?.copyWith(
            color: theme.colorScheme.onSurfaceVariant,
          ),
        ),
        const SizedBox(height: 6),
        Wrap(
          spacing: 8,
          runSpacing: 4,
          children: [
            for (final option in options)
              ChoiceChip(
                label: Text(labelFor(option)),
                selected: option == selected,
                onSelected: (_) => onSelected(option),
              ),
          ],
        ),
      ],
    );
  }
}
