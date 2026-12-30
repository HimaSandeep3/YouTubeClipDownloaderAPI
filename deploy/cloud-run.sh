#!/usr/bin/env bash
# Puts the API on Google Cloud Run. Run it in Google Cloud Shell, from the project folder:
#   bash deploy/cloud-run.sh
set -euo pipefail

REGION="${REGION:-asia-south1}" # Mumbai
SERVICE=clipmaker
SECRET=sarvam-api-key

PROJECT="$(gcloud config get-value project 2>/dev/null)"
if [ -z "$PROJECT" ]; then
  echo "Choose your project first: gcloud config set project YOUR_PROJECT_ID"
  exit 1
fi
NUMBER="$(gcloud projects describe "$PROJECT" --format='value(projectNumber)')"
echo "Project: $PROJECT, region: $REGION"

echo "1/4 Turning on the Google services..."
gcloud services enable run.googleapis.com cloudbuild.googleapis.com \
  artifactregistry.googleapis.com secretmanager.googleapis.com compute.googleapis.com

echo "2/4 Saving the Sarvam key..."
if ! gcloud secrets describe "$SECRET" >/dev/null 2>&1; then
  read -rsp "Paste your Sarvam API key (it stays hidden), then press Enter: " KEY
  echo
  if [ -z "$KEY" ]; then echo "No key was entered."; exit 1; fi
  printf '%s' "$KEY" | gcloud secrets create "$SECRET" --data-file=-
fi

echo "3/4 Setting permissions..."
# The app gets its own account, which can read the key and nothing else
APP_ACCOUNT="$SERVICE-app@$PROJECT.iam.gserviceaccount.com"
if ! gcloud iam service-accounts describe "$APP_ACCOUNT" >/dev/null 2>&1; then
  gcloud iam service-accounts create "$SERVICE-app" --display-name="ClipMaker app"
  sleep 15
fi
gcloud secrets add-iam-policy-binding "$SECRET" --role=roles/secretmanager.secretAccessor \
  --member="serviceAccount:$APP_ACCOUNT" --quiet >/dev/null
gcloud projects add-iam-policy-binding "$PROJECT" --role=roles/run.builder \
  --member="serviceAccount:$NUMBER-compute@developer.gserviceaccount.com" --condition=None --quiet >/dev/null

echo "4/4 Building and starting the app. This takes several minutes..."
# HTTP/2 allows uploads over 32 MB. One instance at most keeps the cost down.
# Files are kept in memory on Cloud Run, so only a few requests are allowed at once.
gcloud run deploy "$SERVICE" --source . --region "$REGION" --quiet \
  --allow-unauthenticated --service-account "$APP_ACCOUNT" \
  --cpu 2 --memory 4Gi --min-instances 0 --max-instances 1 --timeout 1800 \
  --port 8080 --use-http2 \
  --set-secrets "Captions__ApiKey=$SECRET:latest" \
  --update-env-vars "Kestrel__EndpointDefaults__Protocols=Http2,Clips__MaxActiveRequests=4,Clips__MaxParallelJobs=1,Clips__MaxQueueSeconds=300,Clips__ClipTimeoutSeconds=600"

URL="$(gcloud run services describe "$SERVICE" --region "$REGION" --format='value(status.url)')"
echo
echo "Your API is live. Check it: $URL/health"
echo "Use this in Netlify as VITE_API_URL: $URL"
echo
echo "When the website is live, allow it to use the API (put in your own address, no / at the end):"
echo "gcloud run services update $SERVICE --region $REGION --update-env-vars Cors__Origins__0=https://YOUR-SITE.netlify.app"