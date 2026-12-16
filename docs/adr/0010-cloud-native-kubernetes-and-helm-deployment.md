# ADR 0010: Cloud-Native Kubernetes Manifests and Helm Chart Deployment

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

Docker Compose is ideal for local development, but teams adopting Evently as a production starter kit need opinionated, security-hardened cloud-native deployment templates ready for Kubernetes clusters with rolling zero-downtime updates, autoscaling, and strict pod security policies.

## Decision

Provide two complementary Kubernetes deployment artifacts validated automatically in CI:

1. **Raw Kustomize Manifests (`deploy/kubernetes/`)**: Namespace, ConfigMap, Secret template (`secret.example.yaml`), hardened Deployment (`runAsNonRoot`, `readOnlyRootFilesystem`, dropped Linux capabilities, `startupProbe`, `livenessProbe` on `/health/live`, `readinessProbe` on `/health/ready`, `terminationGracePeriodSeconds: 35`), ClusterIP Service, `HorizontalPodAutoscaler` (`autoscaling/v2`), `PodDisruptionBudget`, and `NetworkPolicy`.
2. **Production Helm Chart (`deploy/helm/evently/`)**: Parameterized chart supporting custom image tags, Ingress + TLS, existing Kubernetes Secret references (`existingSecretName`), config-checksum pod rollouts, HPA, and PDB — verified on every PR via `helm lint --strict`, `helm template`, and `kubectl kustomize`.

## Consequences

- **Positive:** Teams can deploy Evently to AKS, EKS, GKE, or self-managed clusters out of the box while adhering to Kubernetes Pod Security Standards (Restricted profile).
- **Negative:** Deployment manifests must be kept synchronized with new configuration keys and health probe paths (enforced by CI lint/render checks).
