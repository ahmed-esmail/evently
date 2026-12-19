{{/*
Expand the name of the chart.
*/}}
{{- define "evently.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 63 | trimSuffix "-" }}
{{- end }}

{{/*
Create a default fully qualified app name.
*/}}
{{- define "evently.fullname" -}}
{{- if .Values.fullnameOverride }}
{{- .Values.fullnameOverride | trunc 63 | trimSuffix "-" }}
{{- else }}
{{- $name := default .Chart.Name .Values.nameOverride }}
{{- if contains $name .Release.Name }}
{{- .Release.Name | trunc 63 | trimSuffix "-" }}
{{- else }}
{{- printf "%s-%s" .Release.Name $name | trunc 63 | trimSuffix "-" }}
{{- end }}
{{- end }}
{{- end }}

{{/*
Create chart name and version as used by the chart label.
*/}}
{{- define "evently.chart" -}}
{{- printf "%s-%s" .Chart.Name .Chart.Version | replace "+" "_" | trunc 63 | trimSuffix "-" }}
{{- end }}

{{/*
Common labels
*/}}
{{- define "evently.labels" -}}
helm.sh/chart: {{ include "evently.chart" . }}
{{ include "evently.selectorLabels" . }}
{{- if .Chart.AppVersion }}
app.kubernetes.io/version: {{ .Chart.AppVersion | quote }}
{{- end }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end }}

{{/*
Selector labels
*/}}
{{- define "evently.selectorLabels" -}}
app.kubernetes.io/name: {{ include "evently.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end }}

{{/*
Create the name of the service account to use
*/}}
{{- define "evently.serviceAccountName" -}}
{{- if .Values.serviceAccount.create }}
{{- default (include "evently.fullname" .) .Values.serviceAccount.name }}
{{- else }}
{{- default "default" .Values.serviceAccount.name }}
{{- end }}
{{- end }}

{{/*
Create the fully qualified name for the EF Core migration hook Job
*/}}
{{- define "evently.migrations.fullname" -}}
{{- printf "%s-migrate" (include "evently.fullname" .) | trunc 63 | trimSuffix "-" }}
{{- end }}

{{/*
Migration hook Job labels (intentionally distinct from evently.selectorLabels
so migration pods are never matched by the API Deployment, Service, or PDB).
*/}}
{{- define "evently.migrations.labels" -}}
helm.sh/chart: {{ include "evently.chart" . }}
app.kubernetes.io/name: {{ include "evently.name" . }}-migrations
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/component: migrations
{{- if .Chart.AppVersion }}
app.kubernetes.io/version: {{ .Chart.AppVersion | quote }}
{{- end }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end }}

{{/*
Resolve the container image reference for the EF Core migration runner
*/}}
{{- define "evently.migrations.image" -}}
{{- $tag := .Values.migrations.image.tag | default (.Values.image.tag | default .Chart.AppVersion) -}}
{{- printf "%s:%s" .Values.migrations.image.repository $tag -}}
{{- end }}

{{/*
Create the service account name for the migration hook Job
*/}}
{{- define "evently.migrations.serviceAccountName" -}}
{{- if .Values.migrations.serviceAccountName }}
{{- .Values.migrations.serviceAccountName }}
{{- else }}
{{- include "evently.serviceAccountName" . }}
{{- end }}
{{- end }}
